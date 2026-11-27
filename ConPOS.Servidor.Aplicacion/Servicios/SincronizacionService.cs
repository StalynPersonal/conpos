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
    IPromocionRepository promociones,
    IInventarioRepository inventario,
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
            TiposOperacion.Abono => RegistrarAbonoAsync(Requerido(operacion.Abono), terminal, cancellationToken),
            TiposOperacion.Cotizacion => RegistrarCotizacionAsync(Requerido(operacion.Cotizacion), terminal, cancellationToken),
            TiposOperacion.Devolucion => RegistrarDevolucionAsync(Requerido(operacion.Devolucion), terminal, almacenId, cancellationToken),
            TiposOperacion.Conduce => RegistrarConduceAsync(Requerido(operacion.Conduce), cancellationToken),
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

        // Una salida de efectivo es un gasto pagado desde la caja: queda "por clasificar" en Finanzas (flujo 3.20).
        if (m.Tipo == TipoMovimientoCaja.Salida)
        {
            compras.AgregarGasto(Comun.Dominio.Compras.Gasto.DeSalidaDeCaja(
                await compras.SiguienteNumeroGastoAsync(cancellationToken), m.Id, terminal.Id, m.Fecha, m.Motivo, m.Monto, m.Usuario));
        }

        return m.Id;
    }

    /// <summary>
    /// Un descuento de promoción debe venir de una promoción que el servidor conoce. No se exige que siga activa: la caja
    /// pudo vender sin conexión con la que tenía vigente (D9); los montos los valida el dominio (no superan el importe).
    /// La única excepción es la oferta respetada de una cotización (D8), que no tiene promoción vigente detrás.
    /// </summary>
    private async Task ValidarPromocionesAsync(VentaEntranteDto v, CancellationToken cancellationToken)
    {
        var ids = v.Lineas.Where(l => l.DescuentoPromocion > 0 && (l.PromocionId is not null || v.CotizacionId is null)).Select(l => l.PromocionId).ToList();
        if (ids.Any(id => id is null))
        {
            throw new DominioException("La venta tiene un descuento de promoción sin la promoción que lo dio.");
        }

        if (v.Lineas.Any(l => l.DescuentoFactura > 0))
        {
            ids.Add(v.PromocionFacturaId ?? throw new DominioException("La venta tiene un descuento por monto de factura sin la promoción que lo dio."));
        }

        foreach (var id in ids.Distinct())
        {
            if (await promociones.ObtenerAsync(id!.Value, cancellationToken) is null)
            {
                throw new DominioException($"La venta tiene un descuento de una promoción que no existe en el servidor ({id}).");
            }
        }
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

        await ValidarPromocionesAsync(v, cancellationToken);

        // Se reconstruye con las mismas reglas que usó la caja; el total debe coincidir.
        var venta = Venta.Registrar(v.Id, terminal.Id, terminal.Numero, v.TurnoId, v.Numero, v.Fecha, v.UsuarioId, v.Usuario,
            v.Cliente, v.TipoComprobante, v.Lineas, v.Pagos, v.ClienteId, v.DiasCredito, v.CotizacionId, v.PromocionFacturaId, v.PromocionFacturaNombre);
        if (venta.Total != v.Total)
        {
            throw new DominioException($"El total de la venta {venta.NumeroTexto} no coincide: la caja envió {v.Total:N2} y el servidor calculó {venta.Total:N2}.");
        }

        var (asignacion, secuencia) = await ConfirmarENcfAsync(
            v.ENcf, venta.TipoComprobante, venta.Fecha, $"la venta {venta.NumeroTexto}", terminal, e => ventas.ExisteENcfAsync(e, cancellationToken), cancellationToken);
        venta.AsignarENcf(v.ENcf!, asignacion.Vencimiento);
        asignacion.RegistrarUso(secuencia);
        ventas.Agregar(venta);

        if (venta.CotizacionId is { } cotizacionId && await cotizaciones.ObtenerAsync(cotizacionId, cancellationToken) is { } cotizacion)
        {
            cotizacion.MarcarFacturada(venta.Id);
        }

        if (venta.EsCredito)
        {
            await RegistrarCreditoAsync(venta, cancellationToken);
        }

        // Salida de inventario por línea con el Id de la línea: el mismo que usó la caja (ADR 0007). Un kit mueve sus
        // componentes, con un Id determinístico por línea y componente (ADR 0018).
        var kits = await productos.ObtenerComponentesAsync(venta.Lineas.Select(l => l.ProductoId).Distinct().ToList(), cancellationToken);
        foreach (var linea in venta.Lineas)
        {
            var referencia = $"Venta {venta.NumeroTexto}";
            if (kits.TryGetValue(linea.ProductoId, out var componentes))
            {
                foreach (var componente in componentes)
                {
                    await motor.AplicarAsync(new MovimientoInventario(
                        InventarioKits.IdMovimiento(linea.Id, componente.ComponenteId), componente.ComponenteId, almacenId, TipoMovimiento.Venta,
                        linea.CantidadBase * componente.Cantidad, null, $"{referencia} (kit {linea.Codigo})", null, venta.Fecha, venta.Usuario, terminal.Id,
                        linea.Id), cancellationToken);
                }

                continue;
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
            a.Monto, a.Metodo, a.Referencia, a.Usuario, a.Aplicaciones);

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
        cliente.ActualizarSaldo(cliente.Saldo, cliente.SaldoAFavor + restante);
        abonos.Agregar(abono);
        await RecalcularSaldoAsync(cliente, cancellationToken);
        return abono.Id;
    }

    private async Task<Guid> RegistrarCotizacionAsync(CotizacionEntranteDto c, Terminal terminal, CancellationToken cancellationToken)
    {
        if (await cotizaciones.ExisteAsync(c.Id, cancellationToken))
        {
            return c.Id;
        }

        var cotizacion = Cotizacion.Registrar(c.Id, terminal.Id, terminal.Numero, c.Numero, c.Fecha, c.VigenciaDias, c.Usuario, c.Cliente,
            c.ClienteId, c.TipoComprobante, c.Lineas);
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
            d.Motivo, venta, await devoluciones.DevueltoPorVentaAsync(venta.Id, cancellationToken), d.Lineas, d.FormaReembolso);
        if (devolucion.Total != d.Total)
        {
            throw new DominioException($"El total de la devolución {devolucion.NumeroTexto} no coincide: la caja envió {d.Total:N2} y el servidor calculó {devolucion.Total:N2}.");
        }

        var (asignacion, secuencia) = await ConfirmarENcfAsync(d.ENcf, TipoComprobanteFiscal.NotaCredito, devolucion.Fecha,
            $"la devolución {devolucion.NumeroTexto}", terminal, e => devoluciones.ExisteENcfAsync(e, cancellationToken), cancellationToken);
        devolucion.AsignarENcf(d.ENcf!);
        asignacion.RegistrarUso(secuencia);
        devoluciones.Agregar(devolucion);

        var kitsDevueltos = await productos.ObtenerComponentesAsync(devolucion.Lineas.Select(l => l.ProductoId).Distinct().ToList(), cancellationToken);
        foreach (var linea in devolucion.Lineas)
        {
            var referencia = $"Devolución {devolucion.NumeroTexto} (venta {devolucion.NumeroVenta})";
            var vendida = venta.Lineas.First(l => l.Id == linea.LineaVentaId);

            // Un kit reingresa los componentes que salieron con esa venta, en proporción a lo devuelto (si el kit cambió
            // después, vuelve lo que realmente se entregó). Sin esos movimientos, los componentes actuales.
            var salidas = await inventario.MovimientosDeLineaAsync(vendida.Id, cancellationToken);
            var componentes = salidas.Count > 0
                ? salidas.Select(m => (m.ProductoId, Cantidad: m.Cantidad * linea.CantidadBase / vendida.CantidadBase)).ToList()
                : kitsDevueltos.TryGetValue(linea.ProductoId, out var actuales)
                    ? actuales.Select(c => (ProductoId: c.ComponenteId, Cantidad: linea.CantidadBase * c.Cantidad)).ToList()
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
        conduces.Agregar(Conduce.Crear(c.Id, venta, c.Destino, c.Direccion, c.Contacto, c.Telefono, c.Lineas));
        return c.Id;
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
                var entidadId = operacion.Venta?.Id ?? operacion.Turno?.Id ?? operacion.MovimientoCaja?.Id ?? operacion.Abono?.Id
                    ?? operacion.Cotizacion?.Id ?? operacion.Devolucion?.Id ?? operacion.Conduce?.Id ?? Guid.Empty;
                sincronizacion.AgregarOperacion(OperacionRecibida.Rechazada(
                    operacion.Id, terminalId, operacion.Secuencia, operacion.Tipo, entidadId, operacion.Fecha, reloj.GetUtcNow(), error));
                var terminal = await terminales.ObtenerPorIdAsync(terminalId, ct);
                terminal?.RegistrarSecuencia(operacion.Secuencia);
            }

            return true;
        }, cancellationToken);
    }
}

public sealed class VentaService(IVentaRepository ventas, ICotizacionRepository cotizaciones, IDevolucionRepository devoluciones) : IVentaService
{
    public async Task<IReadOnlyList<CotizacionResumenDto>> ListarCotizacionesAsync(int maximo, CancellationToken cancellationToken) =>
        (await cotizaciones.ListarAsync(Math.Clamp(maximo, 1, 500), cancellationToken))
            .Select(c => new CotizacionResumenDto(c.Id, c.NumeroTexto, c.Fecha, c.VenceEn, c.ClienteNombre, c.Total, c.Estado, c.Usuario))
            .ToList();

    public async Task<IReadOnlyList<DevolucionResumenDto>> ListarDevolucionesAsync(int maximo, CancellationToken cancellationToken) =>
        (await devoluciones.ListarAsync(Math.Clamp(maximo, 1, 500), cancellationToken))
            .Select(d => new DevolucionResumenDto(d.Id, d.NumeroTexto, d.Fecha, d.NumeroVenta, d.ENcfOriginal, d.ENcf, d.ClienteNombre, d.Total,
                d.FormaReembolso, d.Motivo, d.AutorizadoPor))
            .ToList();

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
