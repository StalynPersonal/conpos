using System.Text.Json;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Despachos;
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
    IClienteRepository clientes,
    ICuentaPorCobrarRepository cuentas,
    IAbonoRepository abonos,
    ICotizacionRepository cotizaciones,
    IDevolucionRepository devoluciones,
    IConduceRepository conduces,
    IComprasRepository compras,
    VerificadorPromociones verificadorPromociones,
    IInventarioRepository inventario,
    MotorInventario motor,
    ITransaccion transaccion,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuarioActual,
    Microsoft.Extensions.Logging.ILogger<SincronizacionService> logger,
    IEmpresaRepository empresas,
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

                // Cada operación lee datos frescos: entre una y otra del mismo lote pueden entrar las de otras cajas
                // (existencias, saldos de clientes y cuentas). Lo que quedó en memoria ya está guardado.
                sincronizacion.DescartarCambios();
            }
            catch (DominioException ex)
            {
                // La transacción ya se deshizo: se descarta lo que quedó en memoria y se deja constancia del rechazo.
                sincronizacion.DescartarCambios();
                await RegistrarRechazoAsync(terminalId, operacion, ex.Message, cancellationToken);
                resultados.Add(new ResultadoOperacionDto(operacion.Id, EstadosOperacion.Rechazada, ex.Message));
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !EsTransitorio(ex))
            {
                // Error técnico (un fallo del programa o un dato que la base no acepta): se aparta con sus datos para
                // reprocesarla desde el panel, y la caja sigue con las demás. Un error transitorio de la base (caída,
                // tiempo de espera) no llega aquí: corta el lote y la caja reintenta todo después.
                sincronizacion.DescartarCambios();
                Microsoft.Extensions.Logging.LoggerExtensions.LogError(logger, ex, "Error técnico al procesar la operación {Tipo} {Id} de la caja {Caja}", operacion.Tipo, operacion.Id, terminal.Numero);
                var error = $"Error técnico: {ex.GetBaseException().Message}";
                await RegistrarRechazoAsync(terminalId, operacion, error, cancellationToken, JsonSerializer.Serialize(operacion));
                resultados.Add(new ResultadoOperacionDto(operacion.Id, EstadosOperacion.Rechazada, error));
            }
        }

        return resultados;
    }

    /// <summary>Caída o tiempo de espera de la base o de la red: conviene reintentar, no apartar la operación.</summary>
    public static bool EsTransitorio(Exception ex)
    {
        for (Exception? actual = ex; actual is not null; actual = actual.InnerException)
        {
            if (actual is TimeoutException or System.Net.Sockets.SocketException or System.Data.Common.DbException { IsTransient: true })
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<OperacionRechazadaDto>> ListarRechazadasAsync(int maximo, CancellationToken cancellationToken)
    {
        var numeros = (await terminales.ListarAsync(cancellationToken)).ToDictionary(t => t.Id, t => t.Numero);
        return (await sincronizacion.ListarRechazadasAsync(Math.Clamp(maximo, 1, 500), cancellationToken))
            .Select(o => Mapear(o, numeros.GetValueOrDefault(o.TerminalId))).ToList();
    }

    public async Task<OperacionRechazadaDto> ReprocesarAsync(Guid operacionId, CancellationToken cancellationToken)
    {
        var usuario = (await usuarioActual.ObtenerAsync(cancellationToken)).Usuario ?? "sistema";
        try
        {
            return await transaccion.EjecutarAsync(async ct =>
            {
                await sincronizacion.BloquearAsync(ct);
                var registro = await sincronizacion.ObtenerOperacionParaActualizarAsync(operacionId, ct) ?? throw new DominioException("La operación no existe.");
                if (!registro.ErrorTecnico || registro.Estado != EstadoOperacionRecibida.Rechazada || registro.Datos is null)
                {
                    throw new DominioException("Solo se reprocesa una operación apartada por un error técnico.");
                }

                var operacion = JsonSerializer.Deserialize<OperacionEntranteDto>(registro.Datos)
                    ?? throw new DominioException("Los datos guardados de la operación están dañados.");
                var terminal = await terminales.ObtenerPorIdAsync(registro.TerminalId, ct) ?? throw new DominioException("La caja no existe.");
                var almacen = await almacenes.ObtenerPrincipalAsync(terminal.SucursalId, ct)
                    ?? throw new DominioException("La sucursal de la caja no tiene almacén principal.");
                var entidadId = await ProcesarAsync(operacion, terminal, almacen.Id, ct);
                registro.MarcarReprocesada(entidadId, reloj.GetUtcNow(), usuario);
                return Mapear(registro, terminal.Numero);
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not DominioException and not OperationCanceledException)
        {
            sincronizacion.DescartarCambios();
            throw new DominioException($"Volvió a fallar: {ex.GetBaseException().Message}");
        }
    }

    private static OperacionRechazadaDto Mapear(OperacionRecibida o, int numeroCaja) => new(
        o.Id, numeroCaja, o.Secuencia, o.Tipo, o.FechaOperacion, o.RecibidaEn, o.Error, o.ErrorTecnico, o.ReprocesadaEn is not null);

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

    private async Task<Guid> ProcesarAsync(OperacionEntranteDto operacion, Terminal terminal, Guid almacenId, CancellationToken cancellationToken)
    {
        operacion = await ResolverClientesAsync(operacion, cancellationToken);
        return await ProcesarResueltaAsync(operacion, terminal, almacenId, cancellationToken);
    }

    /// <summary>Un cliente creado en la caja con un documento que ya existía: sus operaciones van al cliente existente.</summary>
    private async Task<OperacionEntranteDto> ResolverClientesAsync(OperacionEntranteDto o, CancellationToken cancellationToken)
    {
        async Task<Guid?> Resolver(Guid? id) =>
            id is { } valor && await clientes.ObtenerEquivalenciaAsync(valor, cancellationToken) is { } existente ? existente : id;

        if (o.Venta is { ClienteId: not null } v)
        {
            o = o with { Venta = v with { ClienteId = await Resolver(v.ClienteId) } };
        }

        if (o.Abono is { } a)
        {
            o = o with { Abono = a with { ClienteId = (await Resolver(a.ClienteId))!.Value } };
        }

        if (o.Cotizacion is { ClienteId: not null } c)
        {
            o = o with { Cotizacion = c with { ClienteId = await Resolver(c.ClienteId) } };
        }

        return o;
    }

    private Task<Guid> ProcesarResueltaAsync(OperacionEntranteDto operacion, Terminal terminal, Guid almacenId, CancellationToken cancellationToken) =>
        operacion.Tipo switch
        {
            TiposOperacion.TurnoAbierto => AbrirTurnoAsync(Requerido(operacion.Turno), terminal, cancellationToken),
            TiposOperacion.TurnoCerrado => CerrarTurnoAsync(Requerido(operacion.Turno), terminal, cancellationToken),
            TiposOperacion.MovimientoCaja => RegistrarMovimientoAsync(Requerido(operacion.MovimientoCaja), terminal, cancellationToken),
            TiposOperacion.Venta => RegistrarVentaAsync(Requerido(operacion.Venta), terminal, almacenId, cancellationToken),
            TiposOperacion.Abono => RegistrarAbonoAsync(Requerido(operacion.Abono), terminal, cancellationToken),
            TiposOperacion.Cotizacion => RegistrarCotizacionAsync(Requerido(operacion.Cotizacion), terminal, cancellationToken),
            TiposOperacion.Devolucion => RegistrarDevolucionAsync(Requerido(operacion.Devolucion), terminal, almacenId, cancellationToken),
            TiposOperacion.Conduce => RegistrarConduceAsync(Requerido(operacion.Conduce), cancellationToken),
            TiposOperacion.CotizacionAnulada => AnularCotizacionAsync(Requerido(operacion.AnulacionCotizacion), terminal, cancellationToken),
            TiposOperacion.ClienteNuevo => RegistrarClienteNuevoAsync(Requerido(operacion.ClienteNuevo), terminal, cancellationToken),
            _ => throw new DominioException($"Tipo de operación desconocido: {operacion.Tipo}."),
        };

    private static T Requerido<T>(T? valor) where T : class =>
        valor ?? throw new DominioException("La operación llegó sin sus datos.");

    private async Task<Guid> AbrirTurnoAsync(TurnoEntranteDto t, Terminal terminal, CancellationToken cancellationToken)
    {
        if (await turnos.ObtenerAsync(t.Id, cancellationToken) is null)
        {
            turnos.Agregar(Turno.Replicar(t.Id, terminal.Id, t.UsuarioId, t.Usuario, t.NombreUsuario, t.FondoInicial, t.AbiertoEn, t.Numero, t.CodigoCaja));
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
            turno = Turno.Replicar(t.Id, terminal.Id, t.UsuarioId, t.Usuario, t.NombreUsuario, t.FondoInicial, t.AbiertoEn, t.Numero, t.CodigoCaja);
            turnos.Agregar(turno);
        }

        ValidarCaja(turno.TerminalId, terminal);
        turno.RegistrarCierreRecibido(
            cierre.EfectivoEsperado, cierre.TotalVendido, cierre.CerradoPor, cierre.CerradoEn, cierre.Conteo, cierre.Metodos);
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

        movimientosCaja.Agregar(new MovimientoCaja(m.Id, m.TurnoId, terminal.Id, m.Tipo, m.Monto, m.Motivo, m.Usuario, m.AutorizadoPor, m.Fecha, m.SuplidorId));

        // Pago a suplidor en efectivo desde la caja: se aplica a sus facturas pendientes, de la más antigua a la más nueva.
        // El efectivo ya salió: lo que pase de la deuda (o si el suplidor ya no existe) queda como gasto por clasificar.
        if (m.Tipo == TipoMovimientoCaja.PagoSuplidor)
        {
            var suplidor = m.SuplidorId is { } suplidorId ? await compras.ObtenerSuplidorAsync(suplidorId, cancellationToken) : null;
            var pendientes = suplidor is null ? [] : (await compras.ListarCuentasPendientesAsync(suplidor.Id, cancellationToken)).OrderBy(c => c.Fecha).ToList();
            var aplicable = Math.Min(m.Monto, pendientes.Sum(c => c.Saldo));
            if (suplidor is not null && aplicable > 0)
            {
                var pago = new Comun.Dominio.Compras.PagoSuplidor(await compras.SiguienteNumeroPagoAsync(cancellationToken), suplidor.Id, m.Fecha, aplicable,
                    Comun.Dominio.Compras.MetodoPagoSuplidor.Efectivo, $"Caja {terminal.Numero}", m.Usuario);
                pago.Aplicar(pendientes);
                compras.AgregarPago(pago);
            }

            if (m.Monto - aplicable > 0)
            {
                compras.AgregarGasto(Comun.Dominio.Compras.Gasto.DeSalidaDeCaja(
                    await compras.SiguienteNumeroGastoAsync(cancellationToken), m.Id, terminal.Id, m.Fecha,
                    $"{m.Motivo} (sin facturas pendientes por RD$ {m.Monto - aplicable:N2})", m.Monto - aplicable, m.Usuario));
            }
        }

        // Una salida de efectivo es un gasto pagado desde la caja: queda "por clasificar" en Finanzas (flujo 3.20).
        if (m.Tipo == TipoMovimientoCaja.Salida)
        {
            compras.AgregarGasto(Comun.Dominio.Compras.Gasto.DeSalidaDeCaja(
                await compras.SiguienteNumeroGastoAsync(cancellationToken), m.Id, terminal.Id, m.Fecha, m.Motivo, m.Monto, m.Usuario));
        }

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
            v.Cliente, v.TipoComprobante, v.Lineas, v.Pagos, v.ClienteId, v.DiasCredito, v.CotizacionId, v.PromocionFacturaId, v.PromocionFacturaNombre,
            v.CodigoCaja);
        if (venta.Total != v.Total)
        {
            throw new DominioException($"El total de la venta {venta.NumeroTexto} no coincide: la caja envió {v.Total:N2} y el servidor calculó {venta.Total:N2}.");
        }

        await verificadorPromociones.VerificarAsync(venta, terminal.SucursalId, cancellationToken);

        var (asignacion, secuencia) = await ConfirmarENcfAsync(
            v.ENcf, venta.TipoComprobante, venta.Fecha, $"la venta {venta.NumeroTexto}", terminal, e => ventas.ExisteENcfAsync(e, cancellationToken), cancellationToken);
        venta.AsignarENcf(v.ENcf!, asignacion.Vencimiento);
        venta.AsignarPuntos(v.ClienteId is null ? 0 : v.PuntosGanados, v.PorcentajePuntos, v.ClienteId is null ? 0 : v.PuntosCanjeados);
        asignacion.RegistrarUso(secuencia);
        ventas.Agregar(venta);

        // Si la cotización se anuló (en la caja) después de cargarla, la venta igual se hizo: no se rechaza por eso.
        if (venta.CotizacionId is { } cotizacionId && await cotizaciones.ObtenerAsync(cotizacionId, cancellationToken) is { Estado: EstadoCotizacion.Vigente } cotizacion)
        {
            cotizacion.MarcarFacturada(venta.Id);
        }

        if (venta.EsCredito)
        {
            await RegistrarCreditoAsync(venta, cancellationToken);
        }

        if (venta.PuntosGanados > 0 || venta.PuntosCanjeados > 0)
        {
            await RecalcularPuntosAsync(venta.ClienteId!.Value, cancellationToken);
        }

        // Salida de inventario por línea con el Id de la línea: el mismo que usó la caja (ADR 0007). Un kit mueve sus
        // componentes, con un Id determinístico por línea y componente (ADR 0018).
        // Un kit dentro de otro baja hasta los componentes finales (los que llevan inventario).
        var arbol = await productos.ObtenerArbolKitsAsync(venta.Lineas.Select(l => l.ProductoId).Distinct().ToList(), cancellationToken);
        foreach (var linea in venta.Lineas)
        {
            var referencia = $"Venta {venta.NumeroTexto}";
            if (arbol.ContainsKey(linea.ProductoId))
            {
                foreach (var (componenteId, cantidad) in InventarioKits.Expandir(linea.ProductoId, linea.CantidadBase, arbol))
                {
                    await motor.AplicarAsync(new MovimientoInventario(
                        InventarioKits.IdMovimiento(linea.Id, componenteId), componenteId, almacenId, TipoMovimiento.Venta,
                        cantidad, null, $"{referencia} (kit {linea.Codigo})", null, venta.Fecha, venta.Usuario, terminal.Id,
                        linea.Id), cancellationToken);
                }

                continue;
            }

            if (linea.EsServicio)
            {
                continue;   // Un servicio no lleva inventario.
            }

            await motor.AplicarAsync(new MovimientoInventario(
                linea.Id, linea.ProductoId, almacenId, TipoMovimiento.Venta, linea.CantidadBase, null,
                referencia, null, venta.Fecha, venta.Usuario, terminal.Id), cancellationToken);
        }

        return venta.Id;
    }

    /// <summary>
    /// El e-NCF debe ser del tipo esperado, pertenecer a un bloque asignado a esta caja, no haberse usado
    /// antes y estar vigente en la fecha del documento (ADR 0010).
    /// </summary>
    private async Task<(AsignacionSecuencia Asignacion, long Secuencia)> ConfirmarENcfAsync(
        string? encf, TipoComprobanteFiscal tipoEsperado, DateTimeOffset fecha, string documento, Terminal terminal,
        Func<string, Task<bool>> yaUsado, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(encf))
        {
            throw new DominioException($"{Mayuscula(documento)} llegó sin e-NCF.");
        }

        if (!NumeroENcf.TryLeer(encf, out var tipo, out var secuencia))
        {
            throw new DominioException($"{Mayuscula(documento)} tiene un e-NCF con formato inválido ({encf}).");
        }

        if (tipo != tipoEsperado)
        {
            throw new DominioException($"El e-NCF {encf} de {documento} no es del tipo {TiposComprobante.Codigo(tipoEsperado)}.");
        }

        var asignacion = await secuencias.ObtenerAsignacionQueContieneAsync(terminal.Id, tipo, secuencia, cancellationToken)
            ?? throw new DominioException($"El e-NCF {encf} de {documento} no pertenece a ninguna secuencia asignada a la Caja {terminal.Numero}.");

        if (await yaUsado(encf))
        {
            throw new DominioException($"El e-NCF {encf} de {documento} ya fue usado en otra venta.");
        }

        if (HoraDominicana.Fecha(fecha) > asignacion.Vencimiento)
        {
            throw new DominioException($"El e-NCF {encf} de {documento} se usó después del vencimiento de su secuencia ({asignacion.Vencimiento:dd/MM/yyyy}).");
        }

        return (asignacion, secuencia);
    }

    private static string Mayuscula(string texto) => char.ToUpperInvariant(texto[0]) + texto[1..];

    /// <summary>
    /// Factura a crédito: crea la cuenta por cobrar (descontando el saldo a favor del cliente, si tiene) y
    /// recalcula el saldo del cliente, que llega a las cajas con la sincronización.
    /// </summary>
    private async Task RegistrarCreditoAsync(Venta venta, CancellationToken cancellationToken)
    {
        var cliente = await clientes.ObtenerAsync(venta.ClienteId!.Value, cancellationToken)
            ?? throw new DominioException($"El cliente de la venta a crédito {venta.NumeroTexto} no existe en el servidor.");
        var cuenta = CuentaPorCobrar.DeVenta(venta);
        var aplicado = cuenta.Aplicar(cliente.SaldoAFavor);
        cliente.ActualizarSaldo(cliente.Saldo, cliente.SaldoAFavor - aplicado);
        cuentas.Agregar(cuenta);
        await RecalcularSaldoAsync(cliente, cancellationToken);
    }

    /// <summary>Guarda lo pendiente y recalcula los puntos del cliente (llegan a las cajas con la sincronización).</summary>
    private async Task RecalcularPuntosAsync(Guid clienteId, CancellationToken cancellationToken)
    {
        if (await clientes.ObtenerAsync(clienteId, cancellationToken) is not { } cliente)
        {
            return;
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        var programa = (await empresas.ObtenerAsync(cancellationToken))?.ProgramaPuntos ?? ProgramaPuntos.Inactivo;
        var ahora = reloj.GetUtcNow();
        var totales = await ventas.TotalesPuntosAsync(clienteId, programa.CorteVencimiento(ahora), programa.CorteAviso(ahora), cancellationToken);
        var t = totales.GetValueOrDefault(clienteId) ?? TotalesPuntos.Cero;
        cliente.ActualizarPuntos(t.Saldo, t.PorVencer);
    }

    /// <summary>Guarda lo pendiente de la transacción y recalcula el saldo del cliente con sus cuentas.</summary>
    private async Task RecalcularSaldoAsync(Cliente cliente, CancellationToken cancellationToken)
    {
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        cliente.ActualizarSaldo(await cuentas.SumarSaldoAsync(cliente.Id, cancellationToken), cliente.SaldoAFavor);
    }

    /// <summary>
    /// Abono (flujo 3.18): se aplica primero a las facturas que eligió la caja, con los saldos reales del
    /// servidor; lo que sobre va a las demás facturas del cliente (de la más antigua a la más nueva) y lo
    /// que todavía sobre queda como saldo a favor. Puede pasar si dos cajas cobraron la misma factura.
    /// </summary>
    private async Task<Guid> RegistrarAbonoAsync(AbonoEntranteDto a, Terminal terminal, CancellationToken cancellationToken)
    {
        if (await abonos.ExisteAsync(a.Id, cancellationToken))
        {
            return a.Id;
        }

        var turno = await turnos.ObtenerAsync(a.TurnoId, cancellationToken)
            ?? throw new DominioException("El abono llegó antes que la apertura de su turno.");
        ValidarCaja(turno.TerminalId, terminal);
        var cliente = await clientes.ObtenerAsync(a.ClienteId, cancellationToken)
            ?? throw new DominioException("El cliente del abono no existe en el servidor.");

        var abono = Abono.Registrar(a.Id, terminal.Id, terminal.Numero, a.TurnoId, a.Numero, a.Fecha, a.ClienteId, a.ClienteNombre,
            a.Monto, a.Metodo, a.Referencia, a.Usuario, a.Aplicaciones, a.CodigoCaja, a.FormaPagoId, a.FormaPagoNombre);

        var pendientes = await cuentas.ListarPendientesAsync(cliente.Id, cancellationToken);
        var reales = new Dictionary<Guid, decimal>();
        var restante = a.Monto;
        foreach (var propuesta in a.Aplicaciones)
        {
            if (pendientes.FirstOrDefault(c => c.Id == propuesta.CuentaId) is { } cuenta)
            {
                var aplicado = cuenta.Aplicar(Math.Min(propuesta.Monto, restante));
                restante -= aplicado;
                reales[cuenta.Id] = reales.GetValueOrDefault(cuenta.Id) + aplicado;
            }
        }

        foreach (var cuenta in pendientes.Where(c => c.Estado == EstadoCuentaPorCobrar.Pendiente))
        {
            if (restante <= 0)
            {
                break;
            }

            var aplicado = cuenta.Aplicar(restante);
            restante -= aplicado;
            reales[cuenta.Id] = reales.GetValueOrDefault(cuenta.Id) + aplicado;
        }

        abono.RegistrarAplicacionReal(reales.Select(r => new DatosAplicacion(r.Key, r.Value)).ToList());
        abono.AsignarPuntos(a.PuntosGanados);
        cliente.ActualizarSaldo(cliente.Saldo, cliente.SaldoAFavor + restante);
        abonos.Agregar(abono);
        await RecalcularSaldoAsync(cliente, cancellationToken);
        if (abono.PuntosGanados > 0)
        {
            await RecalcularPuntosAsync(cliente.Id, cancellationToken);
        }

        return abono.Id;
    }

    /// <summary>
    /// Alta de cliente desde la caja. Si ya existe uno con ese RNC o cédula, no se duplica: se recuerda que el Id de la caja
    /// es ese cliente (la caja recibe el existente en el próximo pull y descarta el suyo).
    /// </summary>
    private async Task<Guid> RegistrarClienteNuevoAsync(ClienteNuevoEntranteDto c, Terminal terminal, CancellationToken cancellationToken)
    {
        if (await clientes.ObtenerAsync(c.Id, cancellationToken) is not null)
        {
            return c.Id;
        }

        if (await clientes.ObtenerEquivalenciaAsync(c.Id, cancellationToken) is { } yaUnido)
        {
            return yaUnido;
        }

        var cliente = Cliente.CrearEnCaja(c.Id, c.Nombre, c.Documento, c.Telefono, c.Correo, c.Direccion, c.TipoComprobante);
        if (cliente.Documento is { } documento && await clientes.ObtenerPorDocumentoAsync(documento, cancellationToken) is { } existente)
        {
            clientes.AgregarEquivalencia(new EquivalenciaCliente(c.Id, existente.Id, terminal.Id, reloj.GetUtcNow()));
            return existente.Id;
        }

        clientes.Agregar(cliente);
        return cliente.Id;
    }

    private async Task<Guid> AnularCotizacionAsync(AnulacionCotizacionEntranteDto a, Terminal terminal, CancellationToken cancellationToken)
    {
        var cotizacion = await cotizaciones.ObtenerAsync(a.CotizacionId, cancellationToken)
            ?? throw new DominioException("La cotización a anular no existe en el servidor.");
        if (cotizacion.TerminalId != terminal.Id)
        {
            throw new DominioException($"La cotización {cotizacion.NumeroTexto} es de otra caja: solo la anula la caja que la hizo.");
        }

        cotizacion.Anular(a.Usuario, a.Motivo, a.Fecha);
        return cotizacion.Id;
    }

    private async Task<Guid> RegistrarCotizacionAsync(CotizacionEntranteDto c, Terminal terminal, CancellationToken cancellationToken)
    {
        if (await cotizaciones.ExisteAsync(c.Id, cancellationToken))
        {
            return c.Id;
        }

        var cotizacion = Cotizacion.Registrar(c.Id, terminal.Id, terminal.Numero, c.Numero, c.Fecha, c.VigenciaDias, c.Usuario, c.Cliente,
            c.ClienteId, c.TipoComprobante, c.Lineas, c.CodigoCaja);
        if (cotizacion.Total != c.Total)
        {
            throw new DominioException($"El total de la cotización {cotizacion.NumeroTexto} no coincide: la caja envió {c.Total:N2} y el servidor calculó {cotizacion.Total:N2}.");
        }

        cotizaciones.Agregar(cotizacion);
        return cotizacion.Id;
    }

    /// <summary>
    /// Devolución (flujo 3.11): se reconstruye contra la venta del servidor y lo ya devuelto (no se puede
    /// devolver más de lo vendido), se confirma el e-NCF E34, la mercancía vuelve al inventario y, si se
    /// rebaja del crédito, baja la cuenta por cobrar (lo que exceda queda como saldo a favor).
    /// </summary>
    private async Task<Guid> RegistrarDevolucionAsync(DevolucionEntranteDto d, Terminal terminal, Guid almacenId, CancellationToken cancellationToken)
    {
        if (await devoluciones.ExisteAsync(d.Id, cancellationToken))
        {
            return d.Id;
        }

        var turno = await turnos.ObtenerAsync(d.TurnoId, cancellationToken)
            ?? throw new DominioException("La devolución llegó antes que la apertura de su turno.");
        ValidarCaja(turno.TerminalId, terminal);
        var venta = await ventas.ObtenerAsync(d.VentaId, cancellationToken)
            ?? throw new DominioException("La venta de la devolución no está en el servidor.");

        var devolucion = Devolucion.Registrar(d.Id, terminal.Id, terminal.Numero, d.TurnoId, d.Numero, d.Fecha, d.Usuario, d.AutorizadoPor,
            d.Motivo, venta, await devoluciones.DevueltoPorVentaAsync(venta.Id, cancellationToken), d.Lineas, d.FormaReembolso, d.CodigoCaja);
        if (devolucion.Total != d.Total)
        {
            throw new DominioException($"El total de la devolución {devolucion.NumeroTexto} no coincide: la caja envió {d.Total:N2} y el servidor calculó {devolucion.Total:N2}.");
        }

        var (asignacion, secuencia) = await ConfirmarENcfAsync(d.ENcf, TipoComprobanteFiscal.NotaCredito, devolucion.Fecha,
            $"la devolución {devolucion.NumeroTexto}", terminal, e => devoluciones.ExisteENcfAsync(e, cancellationToken), cancellationToken);
        devolucion.AsignarENcf(d.ENcf!);
        devolucion.AsignarPuntos(devolucion.ClienteId is null ? 0 : d.PuntosDescontados);
        asignacion.RegistrarUso(secuencia);
        devoluciones.Agregar(devolucion);

        var kitsDevueltos = await productos.ObtenerArbolKitsAsync(devolucion.Lineas.Select(l => l.ProductoId).Distinct().ToList(), cancellationToken);
        foreach (var linea in devolucion.Lineas)
        {
            var referencia = $"Devolución {devolucion.NumeroTexto} (venta {devolucion.NumeroVenta})";
            var vendida = venta.Lineas.First(l => l.Id == linea.LineaVentaId);

            // Un kit reingresa los componentes que salieron con esa venta, en proporción a lo devuelto (si el kit cambió
            // después, vuelve lo que realmente se entregó). Sin esos movimientos, los componentes actuales.
            var salidas = await inventario.MovimientosDeLineaAsync(vendida.Id, cancellationToken);
            var componentes = salidas.Count > 0
                ? salidas.Select(m => (m.ProductoId, Cantidad: m.Cantidad * linea.CantidadBase / vendida.CantidadBase)).ToList()
                : kitsDevueltos.ContainsKey(linea.ProductoId)
                    ? InventarioKits.Expandir(linea.ProductoId, linea.CantidadBase, kitsDevueltos).Select(c => (ProductoId: c.Key, Cantidad: c.Value)).ToList()
                    : null;
            if (componentes is not null)
            {
                foreach (var (componenteId, cantidad) in componentes)
                {
                    await motor.AplicarAsync(new MovimientoInventario(
                        InventarioKits.IdMovimiento(linea.Id, componenteId), componenteId, almacenId, TipoMovimiento.DevolucionVenta, cantidad, null,
                        $"{referencia} (kit {linea.Codigo})", devolucion.Motivo, devolucion.Fecha, devolucion.Usuario, terminal.Id, linea.Id), cancellationToken);
                }

                continue;
            }

            if (linea.EsServicio)
            {
                continue;   // Un servicio no vuelve al inventario.
            }

            await motor.AplicarAsync(new MovimientoInventario(
                linea.Id, linea.ProductoId, almacenId, TipoMovimiento.DevolucionVenta, linea.CantidadBase, null,
                referencia, devolucion.Motivo, devolucion.Fecha, devolucion.Usuario, terminal.Id), cancellationToken);
        }

        if (devolucion.FormaReembolso == FormaReembolso.RebajaCredito && venta.ClienteId is { } clienteId)
        {
            var cliente = await clientes.ObtenerAsync(clienteId, cancellationToken) ?? throw new DominioException("El cliente de la venta no existe.");
            var aplicado = (await cuentas.ObtenerAsync(venta.Id, cancellationToken))?.Aplicar(devolucion.Total) ?? 0;
            cliente.ActualizarSaldo(cliente.Saldo, cliente.SaldoAFavor + devolucion.Total - aplicado);
            await RecalcularSaldoAsync(cliente, cancellationToken);
        }

        if (devolucion.PuntosDescontados > 0)
        {
            await RecalcularPuntosAsync(devolucion.ClienteId!.Value, cancellationToken);
        }

        return devolucion.Id;
    }

    private async Task<Guid> RegistrarConduceAsync(ConduceEntranteDto c, CancellationToken cancellationToken)
    {
        if (await conduces.ExisteAsync(c.Id, cancellationToken))
        {
            return c.Id;
        }

        var venta = await ventas.ObtenerAsync(c.VentaId, cancellationToken)
            ?? throw new DominioException("La venta del conduce no está en el servidor.");
        // Una caja de una versión anterior no manda número: se le da el siguiente de su caja.
        var numero = c.Numero > 0 ? c.Numero : await conduces.SiguienteNumeroAsync(venta.CodigoCaja, cancellationToken);
        conduces.Agregar(Conduce.Crear(c.Id, numero, venta, c.Destino, c.Direccion, c.Contacto, c.Telefono, c.Lineas));
        return c.Id;
    }

    private static void ValidarCaja(Guid terminalDelTurno, Terminal terminal)
    {
        if (terminalDelTurno != terminal.Id)
        {
            throw new DominioException("El turno pertenece a otra caja.");
        }
    }

    private async Task RegistrarRechazoAsync(
        Guid terminalId, OperacionEntranteDto operacion, string error, CancellationToken cancellationToken, string? datosTecnicos = null)
    {
        await transaccion.EjecutarAsync(async ct =>
        {
            await sincronizacion.BloquearAsync(ct);
            if (await sincronizacion.ObtenerOperacionAsync(operacion.Id, ct) is null)
            {
                var entidadId = operacion.Venta?.Id ?? operacion.Turno?.Id ?? operacion.MovimientoCaja?.Id ?? operacion.Abono?.Id
                    ?? operacion.Cotizacion?.Id ?? operacion.Devolucion?.Id ?? operacion.Conduce?.Id ?? operacion.AnulacionCotizacion?.CotizacionId
                    ?? operacion.ClienteNuevo?.Id ?? Guid.Empty;
                sincronizacion.AgregarOperacion(datosTecnicos is null
                    ? OperacionRecibida.Rechazada(operacion.Id, terminalId, operacion.Secuencia, operacion.Tipo, entidadId, operacion.Fecha, reloj.GetUtcNow(), error)
                    : OperacionRecibida.Apartada(operacion.Id, terminalId, operacion.Secuencia, operacion.Tipo, entidadId, operacion.Fecha, reloj.GetUtcNow(), error,
                        datosTecnicos));
                var terminal = await terminales.ObtenerPorIdAsync(terminalId, ct);
                terminal?.RegistrarSecuencia(operacion.Secuencia);
            }

            return true;
        }, cancellationToken);
    }
}

public sealed class VentaService(
    IVentaRepository ventas, ICotizacionRepository cotizaciones, IDevolucionRepository devoluciones, ITerminalRepository terminales,
    INotaDebitoRepository notasDebito, CajasPorSucursal cajasPorSucursal) : IVentaService
{
    public async Task<DocumentoDetalleDto?> ObtenerDetalleAsync(
        Comun.Dominio.Documentos.TipoDocumento tipo, Guid id, CancellationToken cancellationToken)
    {
        static string Fecha(DateTimeOffset f) => f.ToOffset(HoraDominicana.Desfase).ToString("dd/MM/yyyy HH:mm");
        static string Cliente(string nombre, string? documento) => documento is { Length: > 0 } ? $"{nombre} · {documento}" : nombre;
        static string Comprobante(TipoComprobanteFiscal t) => $"{TiposComprobante.Codigo(t)} · {TiposComprobante.Nombre(t)}";
        var cajas = await cajasPorSucursal.ObtenerAsync(cancellationToken);
        string Caja(Guid terminalId, int numero) => cajas.GetValueOrDefault(terminalId)?.Texto ?? $"Caja {numero}";

        switch (tipo)
        {
            case Comun.Dominio.Documentos.TipoDocumento.Venta:
            {
                if (await ventas.ObtenerAsync(id, cancellationToken) is not { } v)
                {
                    return null;
                }

                var datos = new List<DatoDocumentoDto>
                {
                    new("Fecha", Fecha(v.Fecha)),
                    new("Caja", Caja(v.TerminalId, v.NumeroCaja)),
                    new("Cajero", v.Usuario),
                    new("Cliente", Cliente(v.ClienteNombre, v.ClienteDocumento)),
                    new("Comprobante", Comprobante(v.TipoComprobante)),
                    new("e-NCF", v.ENcf ?? "—"),
                };
                if (v.EsCredito)
                {
                    datos.Add(new("A crédito", $"RD$ {v.MontoCredito:N2}" + (v.FechaLimitePago is { } limite ? $" · vence {limite:dd/MM/yyyy}" : string.Empty)));
                }

                if (v.Cambio > 0)
                {
                    datos.Add(new("Cambio entregado", $"RD$ {v.Cambio:N2}"));
                }

                return new DocumentoDetalleDto(
                    $"Venta {v.NumeroTexto}", datos,
                    v.Lineas.OrderBy(l => l.Orden)
                        .Select(l => new LineaDocumentoDto(l.Codigo, l.Descripcion, l.Unidad, l.Cantidad, l.PrecioUnitario, l.Descuento, l.Total)).ToList(),
                    v.Pagos.Select(p => new PagoDocumentoDto(FormaPago.NombreDe(p.FormaPagoNombre, p.Metodo), p.Referencia, p.Monto)).ToList(),
                    v.Subtotal, v.Descuento, v.Itbis, v.Total);
            }

            case Comun.Dominio.Documentos.TipoDocumento.NotaCredito:
            {
                if (await devoluciones.ObtenerAsync(id, cancellationToken) is not { } d)
                {
                    return null;
                }

                return new DocumentoDetalleDto(
                    $"Devolución {d.NumeroTexto}",
                    [
                        new("Fecha", Fecha(d.Fecha)),
                        new("Caja", Caja(d.TerminalId, d.NumeroCaja)),
                        new("Cajero", d.Usuario),
                        new("Autorizó", d.AutorizadoPor),
                        new("Cliente", Cliente(d.ClienteNombre, d.ClienteDocumento)),
                        new("Venta", $"{d.NumeroVenta} · {d.ENcfOriginal}"),
                        new("Nota de crédito", d.ENcf ?? "—"),
                        new("Reembolso", FormasReembolso.Nombre(d.FormaReembolso)),
                        new("Motivo", d.Motivo),
                    ],
                    d.Lineas.OrderBy(l => l.Orden)
                        .Select(l => new LineaDocumentoDto(l.Codigo, l.Descripcion, l.Unidad, l.Cantidad, l.PrecioUnitario, l.Descuento, l.Total)).ToList(),
                    [],
                    d.Subtotal, d.Lineas.Sum(l => l.Descuento), d.Itbis, d.Total);
            }

            case Comun.Dominio.Documentos.TipoDocumento.Cotizacion:
            {
                if (await cotizaciones.ObtenerAsync(id, cancellationToken) is not { } c)
                {
                    return null;
                }

                var datos = new List<DatoDocumentoDto>
                {
                    new("Fecha", Fecha(c.Fecha)),
                    new("Válida hasta", c.VenceEn.ToString("dd/MM/yyyy")),
                    new("Caja", Caja(c.TerminalId, c.NumeroCaja)),
                    new("Atendió", c.Usuario),
                    new("Cliente", Cliente(c.ClienteNombre, c.ClienteDocumento)),
                    new("Comprobante", Comprobante(c.TipoComprobante)),
                    new("Estado", c.Estado.ToString()),
                };
                if (c.AnuladaEn is { } anulada)
                {
                    datos.Add(new("Anulada", $"{Fecha(anulada)} · {c.AnuladaPor} · {c.MotivoAnulacion}"));
                }

                return new DocumentoDetalleDto(
                    $"Cotización {c.NumeroTexto}", datos,
                    c.Lineas.OrderBy(l => l.Orden)
                        .Select(l => new LineaDocumentoDto(l.Codigo, l.Descripcion, l.Unidad, l.Cantidad, l.PrecioUnitario, l.Descuento + l.DescuentoPromocion, l.Total)).ToList(),
                    [],
                    c.Subtotal, c.Descuento, c.Itbis, c.Total);
            }

            case Comun.Dominio.Documentos.TipoDocumento.NotaDebito:
            {
                if (await notasDebito.ObtenerAsync(id, cancellationToken) is not { } n)
                {
                    return null;
                }

                return new DocumentoDetalleDto(
                    $"Nota de débito {n.NumeroTexto}",
                    [
                        new("Fecha", Fecha(n.Fecha)),
                        new("Emitió", n.Usuario),
                        new("Cliente", Cliente(n.ClienteNombre, n.ClienteDocumento)),
                        new("Venta", $"{n.NumeroVenta} · {n.ENcfOriginal}"),
                        new("Caja de la venta", cajas.GetValueOrDefault(n.TerminalId)?.Texto ?? "—"),
                        new("e-NCF", n.ENcf ?? "—"),
                        new("Motivo", n.Motivo),
                    ],
                    [new LineaDocumentoDto(string.Empty, n.Concepto, string.Empty, 1, n.Total, 0, n.Total)],
                    [],
                    n.Subtotal, 0, n.Itbis, n.Total);
            }

            default:
                return null;
        }
    }

    public async Task<IReadOnlyList<CotizacionResumenDto>> ListarCotizacionesAsync(int maximo, CancellationToken cancellationToken)
    {
        var cajas = await cajasPorSucursal.ObtenerAsync(cancellationToken);
        return (await cotizaciones.ListarAsync(Math.Clamp(maximo, 1, 500), cancellationToken))
            .Select(c =>
            {
                var caja = cajas.GetValueOrDefault(c.TerminalId);
                return new CotizacionResumenDto(c.Id, c.NumeroTexto, c.Fecha, c.VenceEn, c.ClienteNombre, c.Total, c.Estado, c.Usuario,
                    caja?.Texto ?? $"Caja {c.NumeroCaja}", caja?.SucursalId);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<DevolucionResumenDto>> ListarDevolucionesAsync(int maximo, CancellationToken cancellationToken)
    {
        var cajas = await cajasPorSucursal.ObtenerAsync(cancellationToken);
        return (await devoluciones.ListarAsync(Math.Clamp(maximo, 1, 500), cancellationToken))
            .Select(d =>
            {
                var caja = cajas.GetValueOrDefault(d.TerminalId);
                return new DevolucionResumenDto(d.Id, d.NumeroTexto, d.Fecha, d.NumeroVenta, d.ENcfOriginal, d.ENcf, d.ClienteNombre, d.Total,
                    d.FormaReembolso, d.Motivo, d.AutorizadoPor, caja?.Texto ?? $"Caja {d.NumeroCaja}", caja?.SucursalId);
            })
            .ToList();
    }

    public Task<ResumenVentasDto> ResumirDiaAsync(DateOnly dia, CancellationToken cancellationToken) => ResumirDiaAsync(dia, null, cancellationToken);

    public async Task<ResumenVentasDto> ResumirDiaAsync(DateOnly dia, Guid? sucursalId, CancellationToken cancellationToken)
    {
        var cajas = await CajasAsync(sucursalId, cancellationToken);
        var desde = HoraDominicana.InicioDelDia(dia);
        var porCaja = (await ventas.ResumirAsync(desde.ToUniversalTime(), desde.AddDays(1).ToUniversalTime(), cancellationToken))
            .Where(c => cajas is null || cajas.Contains(c.NumeroCaja)).ToList();
        return new ResumenVentasDto(
            porCaja.Sum(c => c.Cantidad), porCaja.Sum(c => c.Total),
            porCaja.Select(c => new VentasPorCajaDto(c.NumeroCaja, c.Cantidad, c.Total)).ToList());
    }

    public async Task<IReadOnlyList<VentasDiaDto>> VentasPorDiaAsync(DateOnly hasta, int dias, Guid? sucursalId, CancellationToken cancellationToken)
    {
        var cajas = await CajasAsync(sucursalId, cancellationToken);
        var resultado = new List<VentasDiaDto>();
        for (var dia = hasta.AddDays(-(Math.Clamp(dias, 1, 90) - 1)); dia <= hasta; dia = dia.AddDays(1))
        {
            var inicio = HoraDominicana.InicioDelDia(dia);
            var porCaja = (await ventas.ResumirAsync(inicio.ToUniversalTime(), inicio.AddDays(1).ToUniversalTime(), cancellationToken))
                .Where(c => cajas is null || cajas.Contains(c.NumeroCaja)).ToList();
            resultado.Add(new VentasDiaDto(dia, porCaja.Sum(c => c.Cantidad), porCaja.Sum(c => c.Total)));
        }

        return resultado;
    }

    /// <summary>Números de las cajas de la sucursal; null = sin filtro.</summary>
    private async Task<HashSet<int>?> CajasAsync(Guid? sucursalId, CancellationToken cancellationToken) =>
        sucursalId is { } id ? (await terminales.ListarAsync(cancellationToken)).Where(t => t.SucursalId == id).Select(t => t.Numero).ToHashSet() : null;

    public async Task<IReadOnlyList<VentaRecibidaDto>> ListarRecientesAsync(int maximo, CancellationToken cancellationToken)
    {
        var cajas = await cajasPorSucursal.ObtenerAsync(cancellationToken);
        var lista = await ventas.ListarRecientesAsync(Math.Clamp(maximo, 1, 500), cancellationToken);
        return lista.Select(v =>
        {
            var caja = cajas.GetValueOrDefault(v.TerminalId);
            return new VentaRecibidaDto(
                v.Id, v.NumeroTexto, v.NumeroCaja, v.Fecha, v.Usuario, v.ClienteNombre, v.TipoComprobante, v.ENcf, v.Total,
                string.Join(" + ", v.Pagos.Select(p => FormaPago.NombreDe(p.FormaPagoNombre, p.Metodo)).Distinct()),
                caja?.Texto ?? $"Caja {v.NumeroCaja}", caja?.SucursalId);
        }).ToList();
    }
}
