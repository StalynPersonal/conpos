using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Suplidores, órdenes de compra y recepción de mercancía (flujo 3.16).</summary>
public interface IComprasService
{
    Task<IReadOnlyList<SuplidorDto>> ListarSuplidoresAsync(string? texto, CancellationToken cancellationToken);
    Task<Guid> CrearSuplidorAsync(GuardarSuplidorDto dto, CancellationToken cancellationToken);
    Task ActualizarSuplidorAsync(Guid id, GuardarSuplidorDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<OrdenCompraDto>> ListarOrdenesAsync(bool soloAbiertas, CancellationToken cancellationToken);
    Task<Guid> CrearOrdenAsync(CrearOrdenDto dto, CancellationToken cancellationToken);

    /// <summary>Edita una orden que aún no tiene mercancía recibida (estado Pendiente).</summary>
    Task EditarOrdenAsync(EditarOrdenDto dto, CancellationToken cancellationToken);

    Task CancelarOrdenAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Entrada al inventario (recalcula el costo promedio), avance de la orden, cuenta por pagar si es a crédito
    /// y E41 si el suplidor es informal. Si difiere de la orden, hay que autorizarlo con un motivo.
    /// </summary>
    Task<RecepcionDto> RegistrarRecepcionAsync(RegistrarRecepcionDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecepcionDto>> ListarRecepcionesAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>
    /// Productos recibidos con vencimiento dentro de los próximos <paramref name="dias"/> días (opcionalmente incluyendo los
    /// ya vencidos), para alertar qué sacar primero. Muestra lo recibido por lote de entrada (número de recepción), no las
    /// existencias actuales.
    /// </summary>
    Task<IReadOnlyList<ProductoPorVencerDto>> ListarProductosPorVencerAsync(int dias, Guid? almacenId, bool incluirVencidos, CancellationToken cancellationToken);

    /// <summary>Documento interno (no fiscal) de la orden de compra para imprimir, en carta o térmico.</summary>
    Task<ArchivoDto?> ComprobanteOrdenAsync(Guid ordenId, FormatoComprobante formato, CancellationToken cancellationToken);

    /// <summary>Documento interno (no fiscal) de la recepción de mercancía para imprimir, en carta o térmico.</summary>
    Task<ArchivoDto?> ComprobanteRecepcionAsync(Guid recepcionId, FormatoComprobante formato, CancellationToken cancellationToken);
}

/// <summary>Cuentas por pagar y gastos (flujos 3.19 y 3.20).</summary>
public interface IFinanzasService
{
    /// <summary>
    /// Nota de crédito o débito del suplidor. La de crédito rebaja sus cuentas por pagar (primero la factura que modifica)
    /// y, si trae líneas, saca la mercancía devuelta del inventario. La de débito crea una cuenta por pagar.
    /// </summary>
    Task<NotaSuplidorDto> RegistrarNotaSuplidorAsync(RegistrarNotaSuplidorDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotaSuplidorDto>> ListarNotasSuplidorAsync(Guid? suplidorId, int maximo, CancellationToken cancellationToken);

    Task<ResumenCuentasPagarDto> ResumirCuentasPagarAsync(Guid? suplidorId, CancellationToken cancellationToken);

    /// <summary>Se aplica a las facturas del suplidor de la más antigua a la más nueva.</summary>
    Task<PagoSuplidorDto> RegistrarPagoAsync(RegistrarPagoSuplidorDto dto, CancellationToken cancellationToken);

    /// <summary>Comprobante de pago (no fiscal): facturas pagadas, saldo pendiente y firmas, en carta o térmico.</summary>
    Task<ArchivoDto?> ComprobantePagoAsync(Guid pagoId, FormatoComprobante formato, CancellationToken cancellationToken);

    Task<IReadOnlyList<CategoriaGastoDto>> ListarCategoriasGastoAsync(CancellationToken cancellationToken);
    Task<Guid> GuardarCategoriaGastoAsync(Guid? id, GuardarCategoriaGastoDto dto, CancellationToken cancellationToken);

    /// <summary>Gasto del panel. Con E43 la empresa emite el comprobante; a crédito genera una cuenta por pagar.</summary>
    Task<GastoDto> RegistrarGastoAsync(RegistrarGastoDto dto, CancellationToken cancellationToken);

    /// <summary>Completa un gasto que vino de una salida de efectivo de una caja.</summary>
    Task<GastoDto> ClasificarGastoAsync(Guid id, ClasificarGastoDto dto, CancellationToken cancellationToken);

    Task<ResumenGastosDto> ResumirGastosAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken);
}
