using ConPOS.Comun.Dominio.Compras;

namespace ConPOS.Comun.Dominio.Repositorios;

/// <summary>Compras, cuentas por pagar y gastos (flujos 3.16, 3.19 y 3.20).</summary>
public interface IComprasRepository
{
    Task<IReadOnlyList<Suplidor>> ListarSuplidoresAsync(string? texto, CancellationToken cancellationToken);
    Task<Suplidor?> ObtenerSuplidorAsync(Guid id, CancellationToken cancellationToken);
    Task<Suplidor?> ObtenerSuplidorPorDocumentoAsync(string documento, CancellationToken cancellationToken);
    void AgregarSuplidor(Suplidor suplidor);

    Task<long> SiguienteNumeroOrdenAsync(CancellationToken cancellationToken);
    Task<OrdenCompra?> ObtenerOrdenAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<OrdenCompra>> ListarOrdenesAsync(bool soloAbiertas, CancellationToken cancellationToken);
    void AgregarOrden(OrdenCompra orden);

    Task<long> SiguienteNumeroRecepcionAsync(CancellationToken cancellationToken);
    Task<RecepcionCompra?> ObtenerRecepcionAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecepcionCompra>> ListarRecepcionesAsync(int maximo, CancellationToken cancellationToken);
    void AgregarRecepcion(RecepcionCompra recepcion);

    /// <summary>Líneas de recepción con vencimiento hasta la fecha dada (ordenadas por vencimiento), para el reporte de próximos a vencer.</summary>
    Task<IReadOnlyList<LineaRecepcionPorVencer>> ListarLineasPorVencerAsync(DateOnly hasta, bool incluirVencidos, DateOnly hoy, Guid? almacenId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CuentaPorPagar>> ListarCuentasPendientesAsync(Guid? suplidorId, CancellationToken cancellationToken);
    void AgregarCuenta(CuentaPorPagar cuenta);

    Task<long> SiguienteNumeroPagoAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<PagoSuplidor>> ListarPagosAsync(Guid? suplidorId, int maximo, CancellationToken cancellationToken);

    /// <summary>El pago con sus aplicaciones (para imprimir su comprobante). Null si no existe.</summary>
    Task<PagoSuplidor?> ObtenerPagoAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Cuentas por pagar por id (pagadas o no).</summary>
    Task<IReadOnlyList<CuentaPorPagar>> ObtenerCuentasAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    void AgregarPago(PagoSuplidor pago);

    Task<long> SiguienteNumeroNotaAsync(CancellationToken cancellationToken);
    Task<bool> ExisteNotaAsync(Guid suplidorId, string ncf, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotaSuplidor>> ListarNotasAsync(Guid? suplidorId, int maximo, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotaSuplidor>> ListarNotasPorFechaComprobanteAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken);
    void AgregarNota(NotaSuplidor nota);

    Task<IReadOnlyList<CategoriaGasto>> ListarCategoriasAsync(CancellationToken cancellationToken);
    Task<CategoriaGasto?> ObtenerCategoriaAsync(Guid id, CancellationToken cancellationToken);
    void AgregarCategoria(CategoriaGasto categoria);

    Task<long> SiguienteNumeroGastoAsync(CancellationToken cancellationToken);
    Task<Gasto?> ObtenerGastoAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Gasto>> ListarGastosAsync(DateTimeOffset desde, DateTimeOffset hasta, bool soloPorClasificar, CancellationToken cancellationToken);
    void AgregarGasto(Gasto gasto);
}
