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
    IUsuarioActual usuarioActual,
    ITransaccion transaccion,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : ISecuenciaService
{
    /// <summary>Un rango que vence en menos de estos días con números sin asignar genera una alerta.</summary>
    public const int DiasAvisoVencimiento = 30;

    private DateOnly Hoy => HoraDominicana.Fecha(reloj.GetUtcNow());

    public async Task<IReadOnlyList<RangoDto>> ListarRangosAsync(CancellationToken cancellationToken)
    {
        var rangos = await secuencias.ListarRangosAsync(cancellationToken);
        var usadas = (await secuencias.ListarAsignacionesAsync(cancellationToken))
            .GroupBy(a => a.RangoId)
            .ToDictionary(g => g.Key, g => g.Sum(a => a.Usadas));
        var hoy = Hoy;

        return rangos
            .OrderBy(r => r.Tipo).ThenBy(r => r.Desde)
            .Select(r => new RangoDto(r.Id, r.Tipo, r.Desde, r.Hasta, r.Vencimiento, r.Cantidad, r.Asignadas, r.Disponibles,
                usadas.GetValueOrDefault(r.Id), r.EstaVencido(hoy) ? "Vencido" : r.Disponibles == 0 ? "Agotado" : "Vigente"))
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
        if (rango.Asignadas > 0)
        {
            throw new DominioException("No se puede eliminar un rango del que ya se asignaron números a las cajas.");
        }

        secuencias.EliminarRango(rango);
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
        var parametros = await secuencias.ListarParametrosAsync(cancellationToken);
        var bloques = (await secuencias.ListarAsignacionesDeCajaAsync(terminalId, cancellationToken))
            .GroupBy(a => a.Tipo)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<AsignacionDto>)g.OrderBy(a => a.Desde).Select(a => Mapear(a, caja)).ToList());

        var resultado = new List<ComprobanteCajaDto>();
        foreach (var tipo in TiposConSecuencia.Admitidos)
        {
            var (habilitado, cantidad, _) = Efectivo(tipo, terminalId, parametros);
            var deTipo = bloques.GetValueOrDefault(tipo) ?? [];
            // El tipo se muestra si está habilitado para la caja o si ya tiene bloques (para verlos y conciliarlos).
            if (habilitado || deTipo.Count > 0)
            {
                resultado.Add(new ComprobanteCajaDto(tipo, habilitado, cantidad, deTipo));
            }
        }

        return resultado;
    }

    public async Task<IReadOnlyList<ParametroSecuenciaDto>> ListarParametrosAsync(CancellationToken cancellationToken)
    {
        var numeros = await NumerosCajaAsync(cancellationToken);
        var guardados = await secuencias.ListarParametrosAsync(cancellationToken);
        var resultado = new List<ParametroSecuenciaDto>();

        foreach (var tipo in TiposConSecuencia.Admitidos)
        {
            var general = guardados.FirstOrDefault(p => p.Tipo == tipo && p.TerminalId is null);
            if (general is not null)
            {
                resultado.Add(new ParametroSecuenciaDto(tipo, null, null, general.Habilitado, general.Cantidad, general.Umbral, false));
            }
            else
            {
                var (habilitado, cantidad, umbral) = ParametroSecuencia.Predeterminado(tipo);
                resultado.Add(new ParametroSecuenciaDto(tipo, null, null, habilitado, cantidad, umbral, true));
            }

            resultado.AddRange(guardados
                .Where(p => p.Tipo == tipo && p.TerminalId is not null)
                .Select(p => new ParametroSecuenciaDto(tipo, p.TerminalId, numeros.GetValueOrDefault(p.TerminalId!.Value), p.Habilitado, p.Cantidad, p.Umbral, false))
                .OrderBy(p => p.NumeroCaja));
        }

        return resultado;
    }

    public async Task GuardarParametroAsync(GuardarParametroSecuenciaDto dto, CancellationToken cancellationToken)
    {
        if (dto.TerminalId is { } terminalId && await terminales.ObtenerPorIdAsync(terminalId, cancellationToken) is null)
        {
            throw new DominioException("La caja no existe.");
        }

        var parametro = await secuencias.ObtenerParametroAsync(dto.Tipo, dto.TerminalId, cancellationToken);
        if (parametro is null)
        {
            secuencias.AgregarParametro(new ParametroSecuencia(dto.Tipo, dto.TerminalId, dto.Habilitado, dto.Cantidad, dto.Umbral));
        }
        else
        {
            parametro.Actualizar(dto.Habilitado, dto.Cantidad, dto.Umbral);
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task EliminarParametroCajaAsync(TipoComprobanteFiscal tipo, Guid terminalId, CancellationToken cancellationToken)
    {
        if (await secuencias.ObtenerParametroAsync(tipo, terminalId, cancellationToken) is { } parametro)
        {
            secuencias.EliminarParametro(parametro);
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        }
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
        var parametros = await secuencias.ListarParametrosAsync(cancellationToken);
        var alertas = new List<AlertaSecuenciaDto>();

        foreach (var tipo in TiposConSecuencia.Admitidos)
        {
            var general = Efectivo(tipo, null, parametros);
            var enAlgunaCaja = general.Habilitado || parametros.Any(p => p.Tipo == tipo && p.TerminalId is not null && p.Habilitado);
            if (!enAlgunaCaja)
            {
                continue;
            }

            var codigo = TiposComprobante.Codigo(tipo);
            var disponibles = rangos.Where(r => r.Tipo == tipo && !r.EstaVencido(hoy)).Sum(r => r.Disponibles);
            if (disponibles == 0)
            {
                alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Error,
                    $"No quedan secuencias {codigo} para asignar a las cajas: solicite un nuevo rango a la DGII y regístrelo aquí."));
            }
            else if (disponibles < 2L * general.Cantidad)
            {
                alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                    $"Quedan {disponibles:N0} e-NCF {codigo} sin asignar (menos de dos asignaciones): solicite un nuevo rango a la DGII."));
            }
        }

        foreach (var rango in rangos.Where(r => r.Disponibles > 0 && !r.EstaVencido(hoy) && r.Vencimiento <= hoy.AddDays(DiasAvisoVencimiento)))
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"El rango {TiposComprobante.Codigo(rango.Tipo)} {rango.Desde:N0}–{rango.Hasta:N0} vence el {rango.Vencimiento:dd/MM/yyyy} con {rango.Disponibles:N0} números sin asignar."));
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

        foreach (var rango in rangos.Where(r => r.Disponibles > 0 && r.EstaVencido(hoy)))
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"El rango {TiposComprobante.Codigo(rango.Tipo)} {rango.Desde:N0}–{rango.Hasta:N0} venció con {rango.Disponibles:N0} números sin usar: anúlelos ante la DGII."));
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
            TiposConSecuencia.Admitidos.Select(t =>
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

    private async Task<Dictionary<Guid, int>> NumerosCajaAsync(CancellationToken cancellationToken) =>
        (await terminales.ListarAsync(cancellationToken)).ToDictionary(t => t.Id, t => t.Numero);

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
