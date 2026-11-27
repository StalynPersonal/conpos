using ConPOS.Comun.Dominio.Compras;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Las consultas de los reportes limitadas a unas cajas (las de una sucursal): ventas, líneas, devoluciones y turnos. Lo
/// central (compras, gastos, inventario, comprobantes) no cambia.
/// </summary>
internal sealed class ConsultasPorCajas(IConsultasReportes todas, IReadOnlySet<int> cajas) : IConsultasReportes
{
    public async Task<IReadOnlyList<LineaVendidaFila>> LineasVendidasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        (await todas.LineasVendidasAsync(desde, hasta, cancellationToken)).Where(l => cajas.Contains(l.NumeroCaja)).ToList();

    public async Task<IReadOnlyList<VentaFila>> VentasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        (await todas.VentasAsync(desde, hasta, cancellationToken)).Where(v => cajas.Contains(v.NumeroCaja)).ToList();

    public async Task<IReadOnlyList<DevolucionFila>> DevolucionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        (await todas.DevolucionesAsync(desde, hasta, cancellationToken)).Where(d => cajas.Contains(d.NumeroCaja)).ToList();

    public async Task<IReadOnlyList<CierreFila>> CierresAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        (await todas.CierresAsync(desde, hasta, cancellationToken)).Where(c => cajas.Contains(c.NumeroCaja)).ToList();

    public Task<IReadOnlyList<RecepcionCompra>> RecepcionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        todas.RecepcionesAsync(desde, hasta, cancellationToken);

    public Task<IReadOnlyList<RecepcionCompra>> RecepcionesPorFechaComprobanteAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken) =>
        todas.RecepcionesPorFechaComprobanteAsync(desde, hasta, cancellationToken);

    public Task<IReadOnlyList<Gasto>> GastosAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        todas.GastosAsync(desde, hasta, cancellationToken);

    public Task<IReadOnlyList<ExistenciaFila>> ExistenciasAsync(Guid? almacenId, CancellationToken cancellationToken) =>
        todas.ExistenciasAsync(almacenId, cancellationToken);

    public Task<IReadOnlyList<KitFila>> KitsAsync(CancellationToken cancellationToken) => todas.KitsAsync(cancellationToken);

    public Task<IReadOnlyList<MovimientosPorTipoFila>> MovimientosPorTipoAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        todas.MovimientosPorTipoAsync(desde, hasta, cancellationToken);

    public Task<IReadOnlyList<ComprobantesFila>> ComprobantesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        todas.ComprobantesAsync(desde, hasta, cancellationToken);
}
