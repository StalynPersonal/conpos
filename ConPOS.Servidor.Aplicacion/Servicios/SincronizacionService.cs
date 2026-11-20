using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Recibe las operaciones de las cajas (inbox idempotente) y entrega los cambios del catálogo.
/// Cada operación se procesa en su propia transacción, bajo un candado global, y se registra con el
/// Id de la caja: si la caja la reenvía, se responde "ya recibida" sin tocar nada (ADR 0009).
/// </summary>
public sealed class SincronizacionService(
    ITerminalRepository terminales,
    IAlmacenConsultaRepository almacenes,
    ISincronizacionRepository sincronizacion,
    IVentaRepository ventas,
    ITurnoRepository turnos,
    IMovimientoCajaRepository movimientosCaja,
    IProductoRepository productos,
    ISecuenciaRepository secuencias,
    MotorInventario motor,
    ITransaccion transaccion,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : ISincronizacionService
{
    public const int LimiteMaximo = 1000;

    public async Task<IReadOnlyList<ResultadoOperacionDto>> RecibirOperacionesAsync(
        Guid terminalId, IReadOnlyList<OperacionEntranteDto> operaciones, CancellationToken cancellationToken)
    {
        var terminal = await TerminalActivaAsync(terminalId, cancellationToken);
        var almacen = await almacenes.ObtenerPrincipalAsync(terminal.SucursalId, cancellationToken)
            ?? throw new DominioException("La sucursal de la caja no tiene almacén principal.");

        var resultados = new List<ResultadoOperacionDto>(operaciones.Count);
        foreach (var operacion in operaciones.OrderBy(o => o.Secuencia))
        {
            try
            {
                var (estado, error) = await transaccion.EjecutarAsync(async ct =>
                {
                    await sincronizacion.BloquearAsync(ct);
                    var previa = await sincronizacion.ObtenerOperacionAsync(operacion.Id, ct);
                    if (previa is not null)
                    {
                        return previa.Estado == EstadoOperacionRecibida.Rechazada
                            ? (EstadosOperacion.Rechazada, previa.Error)
                            : (EstadosOperacion.YaRecibida, (string?)null);
                    }

                    var actual = await terminales.ObtenerPorIdAsync(terminalId, ct) ?? throw new DominioException("La caja no existe.");
                    var entidadId = await ProcesarAsync(operacion, actual, almacen.Id, ct);
                    sincronizacion.AgregarOperacion(OperacionRecibida.Procesada(
                        operacion.Id, terminalId, operacion.Secuencia, operacion.Tipo, entidadId, operacion.Fecha, reloj.GetUtcNow()));
                    actual.RegistrarSecuencia(operacion.Secuencia);
                    return (EstadosOperacion.Procesada, (string?)null);
                }, cancellationToken);

                resultados.Add(new ResultadoOperacionDto(operacion.Id, estado, error));
            }
            catch (DominioException ex)
            {
                // La transacción ya se deshizo: se descarta lo que quedó en memoria y se deja constancia del rechazo.
                sincronizacion.DescartarCambios();
                await RegistrarRechazoAsync(terminalId, operacion, ex.Message, cancellationToken);
                resultados.Add(new ResultadoOperacionDto(operacion.Id, EstadosOperacion.Rechazada, ex.Message));
            }
        }

        return resultados;
    }

    public async Task<IReadOnlyList<T>> ObtenerCambiosAsync<T>(Guid terminalId, long desde, int limite, CancellationToken cancellationToken)
        where T : EntidadSincronizable
    {
        await TerminalActivaAsync(terminalId, cancellationToken);
        return await sincronizacion.CambiosAsync<T>(Math.Max(0, desde), Math.Clamp(limite, 1, LimiteMaximo + 1), cancellationToken);
    }

    public async Task<IReadOnlyList<Existencia>> ObtenerCambiosExistenciasAsync(Guid terminalId, long desde, int limite, CancellationToken cancellationToken)
    {
        var terminal = await TerminalActivaAsync(terminalId, cancellationToken);
        var almacen = await almacenes.ObtenerPrincipalAsync(terminal.SucursalId, cancellationToken)
            ?? throw new DominioException("La sucursal de la caja no tiene almacén principal.");
        return await sincronizacion.CambiosExistenciasAsync(almacen.Id, Math.Max(0, desde), Math.Clamp(limite, 1, LimiteMaximo + 1), cancellationToken);
    }

    public async Task RegistrarLatidoAsync(Guid terminalId, LatidoDto latido, CancellationToken cancellationToken)
    {
        var terminal = await TerminalActivaAsync(terminalId, cancellationToken);
        terminal.RegistrarLatido(latido.VersionApp, latido.OperacionesPendientes, latido.HoraCaja, latido.DiscoLibreMb, reloj.GetUtcNow());

        // Hasta dónde usó la caja cada bloque de e-NCF: el panel lo muestra y la conciliación lo necesita.
        foreach (var consumo in latido.Secuencias ?? [])
        {
            var asignacion = await secuencias.ObtenerAsignacionAsync(consumo.AsignacionId, cancellationToken);
            if (asignacion?.TerminalId == terminalId)
            {
                asignacion.ReportarConsumo(consumo.UltimaUsada);
            }
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    private async Task<Terminal> TerminalActivaAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken);
        return terminal is { EstaActiva: true }
            ? terminal
            : throw new DominioException("La caja no está registrada o fue dada de baja.");
    }

    private Task<Guid> ProcesarAsync(OperacionEntranteDto operacion, Terminal terminal, Guid almacenId, CancellationToken cancellationToken) =>
        operacion.Tipo switch
        {
            TiposOperacion.TurnoAbierto => AbrirTurnoAsync(Requerido(operacion.Turno), terminal, cancellationToken),
            TiposOperacion.TurnoCerrado => CerrarTurnoAsync(Requerido(operacion.Turno), terminal, cancellationToken),
            TiposOperacion.MovimientoCaja => RegistrarMovimientoAsync(Requerido(operacion.MovimientoCaja), terminal, cancellationToken),
            TiposOperacion.Venta => RegistrarVentaAsync(Requerido(operacion.Venta), terminal, almacenId, cancellationToken),
            _ => throw new DominioException($"Tipo de operación desconocido: {operacion.Tipo}."),
        };

    private static T Requerido<T>(T? valor) where T : class =>
        valor ?? throw new DominioException("La operación llegó sin sus datos.");

    private async Task<Guid> AbrirTurnoAsync(TurnoEntranteDto t, Terminal terminal, CancellationToken cancellationToken)
    {
        if (await turnos.ObtenerAsync(t.Id, cancellationToken) is null)
        {
            turnos.Agregar(Turno.Replicar(t.Id, terminal.Id, t.UsuarioId, t.Usuario, t.NombreUsuario, t.FondoInicial, t.AbiertoEn));
        }

        return t.Id;
    }

    private async Task<Guid> CerrarTurnoAsync(TurnoEntranteDto t, Terminal terminal, CancellationToken cancellationToken)
    {
        var cierre = t.Cierre ?? throw new DominioException("El cierre de turno llegó sin sus datos.");
        var turno = await turnos.ObtenerAsync(t.Id, cancellationToken);
        if (turno is null)
        {
            // La apertura se perdió (no debería): el cierre trae todo lo necesario para registrarlo.
            turno = Turno.Replicar(t.Id, terminal.Id, t.UsuarioId, t.Usuario, t.NombreUsuario, t.FondoInicial, t.AbiertoEn);
            turnos.Agregar(turno);
        }

        ValidarCaja(turno.TerminalId, terminal);
        turno.RegistrarCierreRecibido(
            cierre.EfectivoEsperado, cierre.EfectivoContado, cierre.TotalVendido, cierre.MotivoDiferencia, cierre.AutorizadoPor,
            cierre.CerradoPor, cierre.CerradoEn, cierre.Conteo);
        return turno.Id;
    }

    private async Task<Guid> RegistrarMovimientoAsync(MovimientoCajaEntranteDto m, Terminal terminal, CancellationToken cancellationToken)
    {
        if (await movimientosCaja.ExisteAsync(m.Id, cancellationToken))
        {
            return m.Id;
        }

        var turno = await turnos.ObtenerAsync(m.TurnoId, cancellationToken)
            ?? throw new DominioException("El movimiento de caja llegó antes que la apertura de su turno.");
        ValidarCaja(turno.TerminalId, terminal);

        movimientosCaja.Agregar(new MovimientoCaja(m.Id, m.TurnoId, terminal.Id, m.Tipo, m.Monto, m.Motivo, m.Usuario, m.AutorizadoPor, m.Fecha));
        return m.Id;
    }

    private async Task<Guid> RegistrarVentaAsync(VentaEntranteDto v, Terminal terminal, Guid almacenId, CancellationToken cancellationToken)
    {
        if (await ventas.ExisteAsync(v.Id, cancellationToken))
        {
            return v.Id;
        }

        var turno = await turnos.ObtenerAsync(v.TurnoId, cancellationToken)
            ?? throw new DominioException("La venta llegó antes que la apertura de su turno.");
        ValidarCaja(turno.TerminalId, terminal);

        var productoIds = v.Lineas.Select(l => l.ProductoId).Distinct().ToList();
        var conocidos = await productos.ObtenerNombresAsync(productoIds, cancellationToken);
        if (productoIds.FirstOrDefault(id => !conocidos.ContainsKey(id)) is var desconocido && desconocido != Guid.Empty)
        {
            throw new DominioException($"La venta tiene un producto que no existe en el servidor ({desconocido}).");
        }

        // Se reconstruye con las mismas reglas que usó la caja; el total debe coincidir.
        var venta = Venta.Registrar(v.Id, terminal.Id, terminal.Numero, v.TurnoId, v.Numero, v.Fecha, v.UsuarioId, v.Usuario,
            v.Cliente, v.TipoComprobante, v.Lineas, v.Pagos);
        if (venta.Total != v.Total)
        {
            throw new DominioException($"El total de la venta {venta.NumeroTexto} no coincide: la caja envió {v.Total:N2} y el servidor calculó {venta.Total:N2}.");
        }

        await ConfirmarENcfAsync(venta, v.ENcf, terminal, cancellationToken);
        ventas.Agregar(venta);

        // Salida de inventario por línea con el Id de la línea: el mismo que usó la caja (ADR 0007).
        foreach (var linea in venta.Lineas)
        {
            await motor.AplicarAsync(new MovimientoInventario(
                linea.Id, linea.ProductoId, almacenId, TipoMovimiento.Venta, linea.CantidadBase, null,
                $"Venta {venta.NumeroTexto}", null, venta.Fecha, venta.Usuario, terminal.Id), cancellationToken);
        }

        return venta.Id;
    }

    /// <summary>
    /// El e-NCF debe pertenecer a un bloque asignado a esta caja, no haberse usado antes y estar vigente
    /// en la fecha de la venta. Cada uso confirmado se suma al bloque (ADR 0010).
    /// </summary>
    private async Task ConfirmarENcfAsync(Venta venta, string? encf, Terminal terminal, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(encf))
        {
            throw new DominioException($"La venta {venta.NumeroTexto} llegó sin e-NCF.");
        }

        if (!NumeroENcf.TryLeer(encf, out var tipo, out var secuencia))
        {
            throw new DominioException($"La venta {venta.NumeroTexto} tiene un e-NCF con formato inválido ({encf}).");
        }

        var asignacion = await secuencias.ObtenerAsignacionQueContieneAsync(terminal.Id, tipo, secuencia, cancellationToken)
            ?? throw new DominioException($"El e-NCF {encf} de la venta {venta.NumeroTexto} no pertenece a ninguna secuencia asignada a la Caja {terminal.Numero}.");

        if (await ventas.ExisteENcfAsync(encf, cancellationToken))
        {
            throw new DominioException($"El e-NCF {encf} de la venta {venta.NumeroTexto} ya fue usado en otra venta.");
        }

        if (HoraDominicana.Fecha(venta.Fecha) > asignacion.Vencimiento)
        {
            throw new DominioException($"El e-NCF {encf} de la venta {venta.NumeroTexto} se usó después del vencimiento de su secuencia ({asignacion.Vencimiento:dd/MM/yyyy}).");
        }

        venta.AsignarENcf(encf, asignacion.Vencimiento);
        asignacion.RegistrarUso(secuencia);
    }

    private static void ValidarCaja(Guid terminalDelTurno, Terminal terminal)
    {
        if (terminalDelTurno != terminal.Id)
        {
            throw new DominioException("El turno pertenece a otra caja.");
        }
    }

    private async Task RegistrarRechazoAsync(Guid terminalId, OperacionEntranteDto operacion, string error, CancellationToken cancellationToken)
    {
        await transaccion.EjecutarAsync(async ct =>
        {
            await sincronizacion.BloquearAsync(ct);
            if (await sincronizacion.ObtenerOperacionAsync(operacion.Id, ct) is null)
            {
                var entidadId = operacion.Venta?.Id ?? operacion.Turno?.Id ?? operacion.MovimientoCaja?.Id ?? Guid.Empty;
                sincronizacion.AgregarOperacion(OperacionRecibida.Rechazada(
                    operacion.Id, terminalId, operacion.Secuencia, operacion.Tipo, entidadId, operacion.Fecha, reloj.GetUtcNow(), error));
                var terminal = await terminales.ObtenerPorIdAsync(terminalId, ct);
                terminal?.RegistrarSecuencia(operacion.Secuencia);
            }

            return true;
        }, cancellationToken);
    }
}

public sealed class VentaService(IVentaRepository ventas) : IVentaService
{
    public async Task<ResumenVentasDto> ResumirDiaAsync(DateOnly dia, CancellationToken cancellationToken)
    {
        var desde = HoraDominicana.InicioDelDia(dia);
        var porCaja = await ventas.ResumirAsync(desde.ToUniversalTime(), desde.AddDays(1).ToUniversalTime(), cancellationToken);
        return new ResumenVentasDto(
            porCaja.Sum(c => c.Cantidad), porCaja.Sum(c => c.Total),
            porCaja.Select(c => new VentasPorCajaDto(c.NumeroCaja, c.Cantidad, c.Total)).ToList());
    }

    public async Task<IReadOnlyList<VentaRecibidaDto>> ListarRecientesAsync(int maximo, CancellationToken cancellationToken)
    {
        var lista = await ventas.ListarRecientesAsync(Math.Clamp(maximo, 1, 500), cancellationToken);
        return lista.Select(v => new VentaRecibidaDto(
            v.Id, v.NumeroTexto, v.NumeroCaja, v.Fecha, v.Usuario, v.ClienteNombre, v.TipoComprobante, v.ENcf, v.Total,
            string.Join(" + ", v.Pagos.Select(p => MetodosPago.Nombre(p.Metodo)).Distinct()))).ToList();
    }
}
