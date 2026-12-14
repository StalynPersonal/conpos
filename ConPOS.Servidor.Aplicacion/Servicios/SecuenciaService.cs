using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Asignación de secuencia e-NCF (flujo 3.12, ADR 0010). El servidor guarda los rangos que autoriza la
/// DGII (un pool por tipo) y reparte a cada caja bloques contiguos y exclusivos, bajo bloqueo de fila.
/// La caja consume sus números sin conexión; cada venta recibida confirma el uso de su e-NCF.
/// </summary>
public sealed class SecuenciaService(
    ISecuenciaRepository secuencias,
    ITerminalRepository terminales,
    ISucursalRepository sucursales,
    ISincronizacionRepository sincronizacion,
    IFacturacionRepository facturacion,
    IUsuarioActual usuarioActual,
    ITransaccion transaccion,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : ISecuenciaService
{
    /// <summary>Un rango que vence en menos de estos días con números sin asignar genera una alerta.</summary>
    public const int DiasAvisoVencimiento = 30;

    /// <summary>Con esta cantidad de e-NCF restantes (o menos) en una caja se avisa para ampliar su tramo.</summary>
    public const int UmbralAvisoCaja = 20;

    private DateOnly Hoy => HoraDominicana.Fecha(reloj.GetUtcNow());

    public async Task<IReadOnlyList<RangoDto>> ListarRangosAsync(CancellationToken cancellationToken)
    {
        var rangos = await secuencias.ListarRangosAsync(cancellationToken);
        var asignaciones = await secuencias.ListarAsignacionesAsync(cancellationToken);
        // Con asignación manual del tramo, lo disponible se calcula por los números que no están en ningún bloque ni
        // anulados ante la DGII (no por el puntero contiguo): así los huecos que queden al editar vuelven a estar libres.
        var anulaciones = await facturacion.ListarAnulacionesAsync(cancellationToken);
        var ocupados = TramosLibres.OcupadosPorTipo(rangos, asignaciones, anulaciones);
        var porRango = asignaciones
            .GroupBy(a => a.RangoId)
            .ToDictionary(g => g.Key, g => (Asignadas: g.Sum(a => a.Cantidad), Usadas: g.Sum(a => a.Usadas)));
        var hoy = Hoy;

        return rangos
            .OrderBy(r => r.Tipo).ThenBy(r => r.Desde)
            .Select(r =>
            {
                var (asignadas, usadas) = porRango.GetValueOrDefault(r.Id);
                if (r.TomadoPorElPanel is { } tomado)
                {
                    // Tipo del panel: lo tomado por el puntero se emitió, salvo lo que se anuló al cerrar el rango.
                    var anulados = TramosLibres.Superpuestos(tomado.Desde, tomado.Hasta,
                        anulaciones.Where(a => a.Tipo == r.Tipo).Select(a => (a.Desde, a.Hasta)));
                    usadas = (int)(tomado.Hasta - tomado.Desde + 1 - anulados);
                    asignadas = usadas;
                }

                var disponibles = TramosLibres.Contar(r.Desde, r.Hasta, ocupados[r.Tipo]);
                return new RangoDto(r.Id, r.Tipo, r.Desde, r.Hasta, r.Vencimiento, r.Cantidad, asignadas, disponibles,
                    usadas, r.EstaVencido(hoy) ? "Vencido" : disponibles <= 0 ? "Agotado" : "Vigente");
            })
            .ToList();
    }

    public async Task<Guid> RegistrarRangoAsync(RegistrarRangoDto dto, CancellationToken cancellationToken)
    {
        var rango = new RangoSecuencia(dto.Tipo, dto.Desde, dto.Hasta, dto.Vencimiento, Hoy);
        var solapado = (await secuencias.ListarRangosAsync(dto.Tipo, cancellationToken)).FirstOrDefault(r => r.SeSolapaCon(dto.Desde, dto.Hasta));
        if (solapado is not null)
        {
            throw new DominioException(
                $"El rango se solapa con el rango {TiposComprobante.Codigo(dto.Tipo)} {solapado.Desde:N0}–{solapado.Hasta:N0} ya registrado.");
        }

        secuencias.AgregarRango(rango);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return rango.Id;
    }

    public async Task EliminarRangoAsync(Guid id, CancellationToken cancellationToken)
    {
        var rango = await secuencias.ObtenerRangoAsync(id, cancellationToken) ?? throw new DominioException("El rango no existe.");
        if ((await secuencias.ListarAsignacionesAsync(cancellationToken)).Any(a => a.RangoId == id))
        {
            throw new DominioException("No se puede eliminar un rango del que ya se asignaron números a las cajas.");
        }

        if (rango.TomadoPorElPanel is not null
            || (await facturacion.ListarAnulacionesAsync(cancellationToken)).Any(a => a.Tipo == rango.Tipo && rango.SeSolapaCon(a.Desde, a.Hasta)))
        {
            throw new DominioException("No se puede eliminar un rango del que ya se emitieron o anularon números.");
        }

        secuencias.EliminarRango(rango);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task EditarRangoAsync(EditarRangoDto dto, CancellationToken cancellationToken)
    {
        var rango = await secuencias.ObtenerRangoAsync(dto.Id, cancellationToken) ?? throw new DominioException("El rango no existe.");
        var codigo = TiposComprobante.Codigo(rango.Tipo);

        // Lo ya entregado a las cajas o anulado ante la DGII no puede quedar fuera del rango corregido.
        var tramos = (await secuencias.ListarAsignacionesAsync(cancellationToken))
            .Where(a => a.RangoId == rango.Id)
            .Select(a => (a.Desde, a.Hasta))
            .Concat((await facturacion.ListarAnulacionesAsync(cancellationToken))
                .Where(a => a.Tipo == rango.Tipo && (a.RangoId == rango.Id || rango.SeSolapaCon(a.Desde, a.Hasta)))
                .Select(a => (a.Desde, a.Hasta)))
            .ToList();
        if (rango.TomadoPorElPanel is { } tomado)
        {
            tramos.Add(tomado);
        }

        if (tramos.Count > 0)
        {
            var minimo = tramos.Min(t => t.Desde);
            var maximo = tramos.Max(t => t.Hasta);
            if (dto.Desde > minimo || dto.Hasta < maximo)
            {
                throw new DominioException(
                    $"Ya hay números {codigo} del {minimo:N0} al {maximo:N0} asignados a cajas o anulados: el rango corregido debe cubrirlos. " +
                    "Reduzca o quite primero esas secuencias en «Cajas y comprobantes».");
            }
        }

        var solapado = (await secuencias.ListarRangosAsync(rango.Tipo, cancellationToken))
            .FirstOrDefault(r => r.Id != rango.Id && r.SeSolapaCon(dto.Desde, dto.Hasta));
        if (solapado is not null)
        {
            throw new DominioException($"El rango se solapa con el rango {codigo} {solapado.Desde:N0}–{solapado.Hasta:N0} ya registrado.");
        }

        rango.Corregir(dto.Desde, dto.Hasta, dto.Vencimiento);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AsignacionDto>> ListarAsignacionesAsync(CancellationToken cancellationToken)
    {
        var cajas = await TerminalesPorIdAsync(cancellationToken);
        var lista = await secuencias.ListarAsignacionesAsync(cancellationToken);
        return lista
            .OrderBy(a => a.Estado == EstadoAsignacion.Conciliada).ThenByDescending(a => a.AsignadaEn)
            .Select(a => Mapear(a, cajas.GetValueOrDefault(a.TerminalId)))
            .ToList();
    }

    public async Task<IReadOnlyList<ComprobanteCajaDto>> ListarComprobantesDeCajaAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var caja = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken)
            ?? throw new DominioException("La caja no existe.");
        var hoy = Hoy;
        var bloques = (await secuencias.ListarAsignacionesDeCajaAsync(terminalId, cancellationToken))
            .GroupBy(a => a.Tipo)
            .ToDictionary(g => g.Key, g => g.ToList());
        var rangos = await secuencias.ListarRangosAsync(cancellationToken);

        var resultado = new List<ComprobanteCajaDto>();
        // Solo los comprobantes que emite la caja (E33, E41 y E43 se emiten en el panel, directo del rango).
        foreach (var tipo in TiposConSecuencia.DeCaja)
        {
            var deTipo = bloques.GetValueOrDefault(tipo) ?? [];
            // El tramo editable de la caja: su bloque activo/agotado/inactivo (uno). Los congelados/conciliados
            // (solo de cajas dadas de baja) van aparte, de solo lectura, para conciliarlos.
            var editable = deTipo.FirstOrDefault(a => a.Estado is EstadoAsignacion.Activa or EstadoAsignacion.Agotada or EstadoAsignacion.Inactiva);
            var congelados = deTipo
                .Where(a => a.Estado is EstadoAsignacion.Congelada or EstadoAsignacion.Conciliada)
                .OrderBy(a => a.Desde)
                .Select(a => Mapear(a, caja))
                .ToList();
            var rangosTipo = rangos
                .Where(r => r.Tipo == tipo && !r.EstaVencido(hoy))
                .OrderBy(r => r.Desde)
                .Select(r => new RangoDisponibleDto(r.Id, r.Desde, r.Hasta, r.Vencimiento))
                .ToList();

            resultado.Add(new ComprobanteCajaDto(tipo, editable is null ? null : Mapear(editable, caja), congelados, rangosTipo));
        }

        return resultado;
    }

    public async Task<ComprobanteCajaDto> GuardarComprobanteDeCajaAsync(GuardarComprobanteCajaDto dto, CancellationToken cancellationToken)
    {
        await TerminalActivaAsync(dto.TerminalId, cancellationToken);
        TiposConSecuencia.Validar(dto.Tipo);
        if (TiposConSecuencia.EmiteElPanel(dto.Tipo))
        {
            throw new DominioException(
                $"El {TiposComprobante.Codigo(dto.Tipo)} se emite en el panel, no en la caja: toma sus números directamente del rango autorizado.");
        }

        if (dto.Desde < 1 || dto.Hasta < dto.Desde)
        {
            throw new DominioException("La secuencia no es válida: el final debe ser mayor o igual que el inicio.");
        }

        await transaccion.EjecutarAsync(async ct =>
        {
            var hoy = Hoy;
            var codigo = TiposComprobante.Codigo(dto.Tipo);
            var rango = (await secuencias.BloquearRangosAsync(dto.Tipo, ct))
                .FirstOrDefault(r => dto.Desde >= r.Desde && dto.Hasta <= r.Hasta && !r.EstaVencido(hoy))
                ?? throw new DominioException(
                    $"La secuencia {dto.Desde:N0}–{dto.Hasta:N0} no cabe en ningún rango {codigo} autorizado y vigente. Regístrelo o ajústelo en \"Rangos autorizados\".");

            // El bloque editable de esta caja para el tipo (activo/agotado/inactivo). Debe haber a lo sumo uno.
            var deCaja = (await secuencias.ListarAsignacionesDeCajaAsync(dto.TerminalId, ct))
                .Where(a => a.Tipo == dto.Tipo && a.Estado is EstadoAsignacion.Activa or EstadoAsignacion.Agotada or EstadoAsignacion.Inactiva)
                .ToList();
            if (deCaja.Count > 1)
            {
                throw new DominioException("Esta caja tiene varios bloques de este tipo (caso heredado); no se puede editar en línea.");
            }

            var actual = deCaja.FirstOrDefault();

            // No se solapa con el tramo de ninguna otra asignación del mismo tipo (ni de otra caja, ni congelada/conciliada).
            var choque = (await secuencias.ListarAsignacionesAsync(ct))
                .FirstOrDefault(a => a.Tipo == dto.Tipo && a.Id != actual?.Id && dto.Desde <= a.Hasta && dto.Hasta >= a.Desde);
            if (choque is not null)
            {
                var otra = await terminales.ObtenerPorIdAsync(choque.TerminalId, ct);
                throw new DominioException(
                    $"La secuencia se solapa con {choque.Desde:N0}–{choque.Hasta:N0}, ya asignado a la Caja {otra?.NumeroEnSucursal ?? 0}. Elija números que no se repitan entre cajas.");
            }

            // Un número anulado ante la DGII (ANECF) no se puede volver a usar.
            var anulado = (await facturacion.ListarAnulacionesAsync(ct))
                .FirstOrDefault(a => a.Tipo == dto.Tipo && dto.Desde <= a.Hasta && dto.Hasta >= a.Desde);
            if (anulado is not null)
            {
                throw new DominioException(
                    $"La secuencia incluye números {codigo} ya anulados ante la DGII ({anulado.Desde:N0}–{anulado.Hasta:N0}): no se pueden asignar.");
            }

            if (actual is null)
            {
                secuencias.AgregarAsignacion(new AsignacionSecuencia(Guid.CreateVersion7(), rango, dto.TerminalId, dto.Desde, dto.Hasta, reloj.GetUtcNow()));
            }
            else
            {
                actual.Redefinir(rango, dto.Desde, dto.Hasta, reloj.GetUtcNow());
            }

            // El reparto por puntero (cajas sin actualizar que todavía piden solas) no debe entregar este tramo.
            rango.ReservarHasta(dto.Hasta);
            return true;
        }, cancellationToken);

        return (await ListarComprobantesDeCajaAsync(dto.TerminalId, cancellationToken)).First(c => c.Tipo == dto.Tipo);
    }

    public async Task QuitarComprobanteDeCajaAsync(Guid terminalId, TipoComprobanteFiscal tipo, CancellationToken cancellationToken)
    {
        await transaccion.EjecutarAsync(async ct =>
        {
            var deCaja = (await secuencias.ListarAsignacionesDeCajaAsync(terminalId, ct))
                .Where(a => a.Tipo == tipo && a.Estado is EstadoAsignacion.Activa or EstadoAsignacion.Agotada or EstadoAsignacion.Inactiva)
                .ToList();
            foreach (var bloque in deCaja)
            {
                if (bloque.Usadas > 0 || bloque.UltimaReportada is not null)
                {
                    throw new DominioException(
                        $"La caja ya emitió comprobantes {TiposComprobante.Codigo(tipo)}: no se puede quitar la secuencia (déjela o amplíela).");
                }

                secuencias.EliminarAsignacion(bloque);
            }

            return true;
        }, cancellationToken);
    }

    public async Task<AsignacionDto> ConciliarAsync(Guid asignacionId, CancellationToken cancellationToken)
    {
        var asignacion = await secuencias.ObtenerAsignacionAsync(asignacionId, cancellationToken)
            ?? throw new DominioException("La asignación no existe.");
        var usuario = (await usuarioActual.ObtenerAsync(cancellationToken)).Usuario ?? "sistema";

        asignacion.Conciliar(usuario, reloj.GetUtcNow());
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);

        return await MapearUnaAsync(asignacion, cancellationToken);
    }

    public async Task<AsignacionDto> CrearAsignacionManualAsync(CrearAsignacionManualDto dto, CancellationToken cancellationToken)
    {
        var terminal = await TerminalActivaAsync(dto.TerminalId, cancellationToken);
        if (!TiposConSecuencia.EsAdmitido(dto.Tipo))
        {
            throw new DominioException($"El tipo de comprobante {(int)dto.Tipo} no se usa en ConPOS.");
        }

        if (TiposConSecuencia.EmiteElPanel(dto.Tipo))
        {
            throw new DominioException($"El {TiposComprobante.Codigo(dto.Tipo)} se emite en el panel, no en la caja.");
        }

        if (dto.Cantidad is < 1 or > ParametroSecuencia.CantidadMaxima)
        {
            throw new DominioException($"La cantidad debe estar entre 1 y {ParametroSecuencia.CantidadMaxima:N0}.");
        }

        var asignacion = await transaccion.EjecutarAsync(async ct =>
        {
            var hoy = Hoy;
            var rango = (await secuencias.BloquearRangosLibresAsync(dto.Tipo, ct)).FirstOrDefault(r => !r.EstaVencido(hoy))
                ?? throw new DominioException(
                    $"No hay secuencias {TiposComprobante.Codigo(dto.Tipo)} disponibles en el servidor: registre un nuevo rango autorizado por la DGII.");

            var (desde, hasta) = rango.Tomar(dto.Cantidad, hoy);
            var nueva = AsignacionSecuencia.Manual(Guid.CreateVersion7(), rango, dto.TerminalId, desde, hasta, reloj.GetUtcNow());
            secuencias.AgregarAsignacion(nueva);
            return nueva;
        }, cancellationToken);

        return Mapear(asignacion, terminal);
    }

    public async Task ActivarAsignacionAsync(Guid asignacionId, CancellationToken cancellationToken)
    {
        var asignacion = await secuencias.ObtenerAsignacionAsync(asignacionId, cancellationToken)
            ?? throw new DominioException("La asignación no existe.");
        asignacion.Activar();
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task EliminarAsignacionInactivaAsync(Guid asignacionId, CancellationToken cancellationToken)
    {
        await transaccion.EjecutarAsync(async ct =>
        {
            var asignacion = await secuencias.ObtenerAsignacionAsync(asignacionId, ct)
                ?? throw new DominioException("La asignación no existe.");
            if (asignacion.Estado != EstadoAsignacion.Inactiva)
            {
                throw new DominioException("Solo se eliminan bloques inactivos (los que la caja todavía no recibió).");
            }

            var rango = await secuencias.ObtenerRangoAsync(asignacion.RangoId, ct)
                ?? throw new DominioException("El rango de la asignación no existe.");
            // Los números vuelven al pool solo si este es el último bloque del rango (la cola).
            rango.Devolver(asignacion.Desde, asignacion.Hasta);
            secuencias.EliminarAsignacion(asignacion);
            return true;
        }, cancellationToken);
    }

    public async Task<AsignacionDto> EditarAsignacionInactivaAsync(EditarAsignacionDto dto, CancellationToken cancellationToken)
    {
        if (dto.Cantidad is < 1 or > ParametroSecuencia.CantidadMaxima)
        {
            throw new DominioException($"La cantidad debe estar entre 1 y {ParametroSecuencia.CantidadMaxima:N0}.");
        }

        var asignacion = await transaccion.EjecutarAsync(async ct =>
        {
            var actual = await secuencias.ObtenerAsignacionAsync(dto.AsignacionId, ct)
                ?? throw new DominioException("La asignación no existe.");
            if (actual.Estado != EstadoAsignacion.Inactiva)
            {
                throw new DominioException("Solo se edita la cantidad de un bloque inactivo.");
            }

            var rango = await secuencias.ObtenerRangoAsync(actual.RangoId, ct)
                ?? throw new DominioException("El rango de la asignación no existe.");

            // Editar = devolver el bloque al pool (debe ser la cola) y volver a tomar la nueva cantidad.
            rango.Devolver(actual.Desde, actual.Hasta);
            secuencias.EliminarAsignacion(actual);
            var (desde, hasta) = rango.Tomar(dto.Cantidad, Hoy);
            var nueva = AsignacionSecuencia.Manual(Guid.CreateVersion7(), rango, actual.TerminalId, desde, hasta, reloj.GetUtcNow());
            secuencias.AgregarAsignacion(nueva);
            return nueva;
        }, cancellationToken);

        return await MapearUnaAsync(asignacion, cancellationToken);
    }

    public async Task MoverRestantesAsync(MoverRestantesDto dto, CancellationToken cancellationToken)
    {
        // La caja de destino debe existir y estar activa (recibirá el bloque al sincronizar tras activarlo).
        await TerminalActivaAsync(dto.TerminalDestinoId, cancellationToken);

        await transaccion.EjecutarAsync(async ct =>
        {
            var origen = await secuencias.ObtenerAsignacionAsync(dto.AsignacionId, ct)
                ?? throw new DominioException("La asignación de origen no existe.");
            if (origen.TerminalId == dto.TerminalDestinoId)
            {
                throw new DominioException("La caja de destino debe ser distinta de la de origen.");
            }

            var rango = await secuencias.ObtenerRangoAsync(origen.RangoId, ct)
                ?? throw new DominioException("El rango de la asignación no existe.");

            // Recorta la cola sin usar del bloque de origen (baja su Hasta); esos números no vuelven al pool.
            var (desde, hasta) = origen.RecortarRestantes(dto.Cantidad);
            var movido = AsignacionSecuencia.Manual(Guid.CreateVersion7(), rango, dto.TerminalDestinoId, desde, hasta, reloj.GetUtcNow());
            secuencias.AgregarAsignacion(movido);
            return true;
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<AlertaSecuenciaDto>> ObtenerAlertasAsync(CancellationToken cancellationToken)
    {
        var hoy = Hoy;
        var rangos = await secuencias.ListarRangosAsync(cancellationToken);
        var asignaciones = await secuencias.ListarAsignacionesAsync(cancellationToken);
        var cajas = await TerminalesPorIdAsync(cancellationToken);
        var alertas = new List<AlertaSecuenciaDto>();

        // Disponible por rango: los números que no están en ningún bloque ni anulados (para teclear nuevos tramos).
        var ocupados = TramosLibres.OcupadosPorTipo(rangos, asignaciones, await facturacion.ListarAnulacionesAsync(cancellationToken));
        long Disponibles(RangoSecuencia r) => TramosLibres.Contar(r.Desde, r.Hasta, ocupados[r.Tipo]);

        // Pocos o ningún e-NCF por caja: ahora los tramos se asignan a mano, así que se avisa por caja y comprobante.
        foreach (var bloque in asignaciones.Where(a => a.Estado is EstadoAsignacion.Activa or EstadoAsignacion.Agotada))
        {
            if (cajas.GetValueOrDefault(bloque.TerminalId) is not { Estado: EstadoTerminal.Activa } caja)
            {
                continue;
            }

            var codigo = TiposComprobante.Codigo(bloque.Tipo);
            if (bloque.Estado == EstadoAsignacion.Agotada || bloque.RestantesConocidas <= 0)
            {
                alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Error,
                    $"La Caja {caja.NumeroEnSucursal} se quedó sin e-NCF {codigo}: amplíe su secuencia o asígnele una nueva en \"Cajas y comprobantes\"."));
            }
            else if (bloque.RestantesConocidas <= UmbralAvisoCaja)
            {
                alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                    $"A la Caja {caja.NumeroEnSucursal} le quedan {bloque.RestantesConocidas:N0} e-NCF {codigo}: amplíe su secuencia pronto."));
            }
        }

        foreach (var rango in rangos.Where(r => Disponibles(r) > 0 && !r.EstaVencido(hoy) && r.Vencimiento <= hoy.AddDays(DiasAvisoVencimiento)))
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"El rango {TiposComprobante.Codigo(rango.Tipo)} {rango.Desde:N0}–{rango.Hasta:N0} vence el {rango.Vencimiento:dd/MM/yyyy} con {Disponibles(rango):N0} números sin asignar."));
        }

        var congeladas = asignaciones.Count(a => a.Estado == EstadoAsignacion.Congelada);
        if (congeladas > 0)
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"{congeladas} secuencia(s) de cajas dadas de baja pendientes de conciliar."));
        }

        var porAnular = asignaciones.Where(a => a.Estado == EstadoAsignacion.Conciliada && a.AnulacionId is null).Sum(a => a.LibresParaAnular);
        if (porAnular > 0)
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"{porAnular:N0} e-NCF libres de cajas dadas de baja deben anularse ante la DGII (ANECF): use \"Anular ante la DGII\" en Asignaciones."));
        }

        foreach (var rango in rangos.Where(r => Disponibles(r) > 0 && r.EstaVencido(hoy)))
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"El rango {TiposComprobante.Codigo(rango.Tipo)} {rango.Desde:N0}–{rango.Hasta:N0} venció con {Disponibles(rango):N0} números sin usar: anúlelos ante la DGII."));
        }

        return alertas;
    }

    public async Task<SecuenciasCajaDto> ObtenerParaCajaAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var terminal = await TerminalActivaAsync(terminalId, cancellationToken);
        var sucursal = await sucursales.ObtenerPorIdAsync(terminal.SucursalId, cancellationToken)
            ?? throw new DominioException("La sucursal de la caja no existe.");
        var parametros = await secuencias.ListarParametrosAsync(cancellationToken);
        var asignaciones = await secuencias.ListarAsignacionesDeCajaAsync(terminalId, cancellationToken);
        var numeros = await sincronizacion.UltimosNumerosAsync(terminal.CodigoCaja(sucursal.Codigo), cancellationToken);

        return new SecuenciasCajaDto(
            // También las agotadas: una caja restaurada desde un respaldo debe saber que ya las gastó.
            asignaciones.Where(a => a.Estado is EstadoAsignacion.Activa or EstadoAsignacion.Agotada).Select(MapearCaja).ToList(),
            TiposConSecuencia.DeCaja.Select(t =>
            {
                var p = Efectivo(t, terminalId, parametros);
                return new ParametroCajaDto(t, p.Habilitado, p.Cantidad, p.Umbral);
            }).ToList(),
            numeros);
    }

    public async Task<ResultadoSolicitudDto> SolicitarAsync(Guid terminalId, SolicitudSecuenciaDto solicitud, CancellationToken cancellationToken)
    {
        await TerminalActivaAsync(terminalId, cancellationToken);
        if (!TiposConSecuencia.EsAdmitido(solicitud.Tipo))
        {
            return new ResultadoSolicitudDto(null, $"El tipo de comprobante {(int)solicitud.Tipo} no se usa en ConPOS.");
        }

        if (TiposConSecuencia.EmiteElPanel(solicitud.Tipo))
        {
            return new ResultadoSolicitudDto(null, $"El {TiposComprobante.Codigo(solicitud.Tipo)} se emite en el panel, no en la caja.");
        }

        var codigo = TiposComprobante.Codigo(solicitud.Tipo);
        var parametro = Efectivo(solicitud.Tipo, terminalId, await secuencias.ListarParametrosAsync(cancellationToken));

        return await transaccion.EjecutarAsync(async ct =>
        {
            // Reintento de una solicitud cuya respuesta no llegó: se devuelve la misma asignación.
            if (await secuencias.ObtenerAsignacionPorSolicitudAsync(solicitud.SolicitudId, ct) is { } previa)
            {
                return previa.TerminalId == terminalId
                    ? new ResultadoSolicitudDto(MapearCaja(previa), null)
                    : new ResultadoSolicitudDto(null, "La solicitud pertenece a otra caja.");
            }

            if (!parametro.Habilitado)
            {
                return new ResultadoSolicitudDto(null, $"El comprobante {codigo} no está habilitado para esta caja.");
            }

            if (solicitud.Restantes > parametro.Umbral)
            {
                return new ResultadoSolicitudDto(null,
                    $"La caja todavía tiene {solicitud.Restantes:N0} e-NCF {codigo}; se asignan más al bajar de {parametro.Umbral:N0}.");
            }

            var hoy = Hoy;
            var rango = (await secuencias.BloquearRangosLibresAsync(solicitud.Tipo, ct)).FirstOrDefault(r => !r.EstaVencido(hoy));
            if (rango is null)
            {
                return new ResultadoSolicitudDto(null,
                    $"No hay secuencias {codigo} disponibles en el servidor: el administrador debe registrar un nuevo rango autorizado por la DGII.");
            }

            var (desde, hasta) = rango.Tomar(parametro.Cantidad, hoy);
            var asignacion = new AsignacionSecuencia(solicitud.SolicitudId, rango, terminalId, desde, hasta, reloj.GetUtcNow());
            secuencias.AgregarAsignacion(asignacion);
            return new ResultadoSolicitudDto(MapearCaja(asignacion), null);
        }, cancellationToken);
    }

    /// <summary>Parámetro que aplica: el propio de la caja, si no el general guardado, si no el de fábrica.</summary>
    internal static (bool Habilitado, int Cantidad, int Umbral) Efectivo(
        TipoComprobanteFiscal tipo, Guid? terminalId, IReadOnlyList<ParametroSecuencia> parametros)
    {
        var p = (terminalId is null ? null : parametros.FirstOrDefault(x => x.Tipo == tipo && x.TerminalId == terminalId))
            ?? parametros.FirstOrDefault(x => x.Tipo == tipo && x.TerminalId is null);
        return p is null ? ParametroSecuencia.Predeterminado(tipo) : (p.Habilitado, p.Cantidad, p.Umbral);
    }

    private async Task<Comun.Dominio.Terminales.Terminal> TerminalActivaAsync(Guid terminalId, CancellationToken cancellationToken) =>
        await terminales.ObtenerPorIdAsync(terminalId, cancellationToken) is { EstaActiva: true } terminal
            ? terminal
            : throw new DominioException("La caja no está registrada o fue dada de baja.");

    private async Task<Dictionary<Guid, Terminal>> TerminalesPorIdAsync(CancellationToken cancellationToken) =>
        (await terminales.ListarAsync(cancellationToken)).ToDictionary(t => t.Id);

    private async Task<AsignacionDto> MapearUnaAsync(AsignacionSecuencia a, CancellationToken cancellationToken) =>
        Mapear(a, await terminales.ObtenerPorIdAsync(a.TerminalId, cancellationToken));

    private static AsignacionCajaDto MapearCaja(AsignacionSecuencia a) => new(a.Id, a.Tipo, a.Desde, a.Hasta, a.Vencimiento,
        a.UltimaUsada is null && a.UltimaReportada is null ? null : Math.Max(a.UltimaUsada ?? 0, a.UltimaReportada ?? 0));

    private static AsignacionDto Mapear(AsignacionSecuencia a, Terminal? caja) => new(
        a.Id, caja?.Numero ?? 0, a.TerminalId, a.Tipo, a.Desde, a.Hasta, a.Vencimiento, a.AsignadaEn, a.Estado, a.Usadas,
        a.UltimaUsada, a.UltimaReportada, a.RestantesConocidas, a.Inciertas, a.AnularDesde, a.AnularHasta, a.ConciliadaEn, a.ConciliadaPor,
        a.AnulacionId, caja?.Estado ?? EstadoTerminal.Activa);
}
