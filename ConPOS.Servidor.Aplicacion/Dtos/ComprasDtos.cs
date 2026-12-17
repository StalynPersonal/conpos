using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Compras;

namespace ConPOS.Servidor.Aplicacion.Dtos;

/// <param name="TipoRetencionIsr">Retención de ISR que se propone al recibirle con E41 (código del 606); null si no tiene.</param>
public sealed record SuplidorDto(
    Guid Id, string Nombre, string? Documento, string? Telefono, string? Correo, string? Direccion, int DiasCredito, bool Informal, bool Activo,
    decimal Saldo, int? TipoRetencionIsr = null, decimal PorcentajeIsr = 0m, TipoSuplidor Tipo = TipoSuplidor.Mercancia);

public sealed record GuardarSuplidorDto(
    string Nombre, string? Documento, string? Telefono, string? Correo, string? Direccion, int DiasCredito, bool Informal, bool Activo,
    int? TipoRetencionIsr = null, decimal PorcentajeIsr = 0m, TipoSuplidor Tipo = TipoSuplidor.Mercancia);

public sealed record LineaOrdenDto(Guid ProductoId, decimal Cantidad, decimal CostoEsperado);

public sealed record CrearOrdenDto(
    Guid SuplidorId, Guid AlmacenId, string? Notas, IReadOnlyList<LineaOrdenDto> Lineas,
    CondicionPago Condicion = CondicionPago.Contado, int TipoBienServicio = TiposBienServicio.CostoDeVenta);

public sealed record EditarOrdenDto(
    Guid Id, Guid SuplidorId, Guid AlmacenId, string? Notas, IReadOnlyList<LineaOrdenDto> Lineas,
    CondicionPago Condicion = CondicionPago.Contado, int TipoBienServicio = TiposBienServicio.CostoDeVenta);

/// <param name="Itbis">ITBIS estimado de la línea con la tasa actual del producto (el real sale en la recepción).</param>
public sealed record LineaOrdenDetalleDto(
    Guid ProductoId, string Codigo, string Descripcion, decimal Cantidad, decimal CostoEsperado, decimal Recibida, decimal Itbis = 0)
{
    public decimal Pendiente => Cantidad - Recibida;
}

public sealed record OrdenCompraDto(
    Guid Id, string Numero, Guid SuplidorId, string Suplidor, Guid AlmacenId, DateTimeOffset Fecha, EstadoOrdenCompra Estado, decimal TotalEsperado,
    string? Notas, IReadOnlyList<LineaOrdenDetalleDto> Lineas, CondicionPago Condicion, int TipoBienServicio)
{
    /// <summary>ITBIS estimado (tasa actual de cada producto); el TotalEsperado es sin ITBIS.</summary>
    public decimal ItbisEstimado => Lineas.Sum(l => l.Itbis);

    public decimal TotalConItbis => TotalEsperado + ItbisEstimado;
}

/// <param name="CostoUnitario">Por unidad base, sin ITBIS.</param>
/// <param name="FechaVencimiento">Vencimiento del producto recibido (opcional, solo si aplica).</param>
public sealed record LineaRecepcionDto(Guid ProductoId, decimal Cantidad, decimal CostoUnitario, DateOnly? FechaVencimiento = null);

/// <param name="AutorizarDiferencias">El usuario autoriza recibir con cantidades o costos distintos a la orden.</param>
/// <param name="PorcentajeIsrRetenido">Solo para suplidores informales (E41).</param>
/// <param name="TipoRetencionIsr">Tipo de retención de ISR del 606 (E41); null con 3 por defecto si hay porcentaje.</param>
public sealed record RegistrarRecepcionDto(
    Guid SuplidorId,
    Guid? OrdenCompraId,
    Guid AlmacenId,
    ComprobanteCompra Comprobante,
    string? NcfSuplidor,
    DateOnly FechaComprobante,
    CondicionPago Condicion,
    DateOnly? Vencimiento,
    int TipoBienServicio,
    decimal PorcentajeIsrRetenido,
    bool AutorizarDiferencias,
    string? MotivoDiferencia,
    IReadOnlyList<LineaRecepcionDto> Lineas,
    string? Referencia = null,
    int? TipoRetencionIsr = null);

public sealed record RecepcionLineaDto(
    Guid ProductoId, string Codigo, string Descripcion, decimal Cantidad, decimal CostoUnitario, decimal Subtotal, decimal Itbis, DateOnly? FechaVencimiento = null);

public sealed record RecepcionDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string Suplidor, Guid AlmacenId, string? OrdenCompra, ComprobanteCompra Comprobante, string? Ncf, string? ENcf,
    CondicionPago Condicion, decimal Subtotal, decimal Itbis, decimal Total, decimal Retenciones, decimal APagar, string? DiferenciaAutorizadaPor, string? MotivoDiferencia,
    IReadOnlyList<RecepcionLineaDto> Lineas, string? Referencia = null);

/// <summary>Producto recibido con vencimiento, para el reporte de próximos a vencer.</summary>
/// <param name="DiasParaVencer">Días desde hoy hasta el vencimiento; negativo si ya venció.</param>
public sealed record ProductoPorVencerDto(
    Guid ProductoId, string Codigo, string Descripcion, DateOnly Vencimiento, int DiasParaVencer, decimal Cantidad,
    string Suplidor, Guid AlmacenId, string Recepcion, string? Referencia, DateTimeOffset FechaRecepcion);

public sealed record CuentaPorPagarDto(
    Guid Id, Guid SuplidorId, string Suplidor, OrigenCuentaPorPagar Origen, string Documento, DateTimeOffset Fecha, DateOnly Vencimiento,
    decimal Monto, decimal Saldo, int DiasParaVencer);

public sealed record PagoSuplidorDto(Guid Id, string Numero, DateTimeOffset Fecha, string Suplidor, decimal Monto, MetodoPagoSuplidor Metodo, string? Referencia, string Usuario);

public sealed record RegistrarPagoSuplidorDto(Guid SuplidorId, decimal Monto, MetodoPagoSuplidor Metodo, string? Referencia);

/// <param name="Vencidas">Saldo de facturas vencidas.</param>
/// <param name="ProximosSieteDias">Saldo que vence en los próximos 7 días.</param>
public sealed record ResumenCuentasPagarDto(decimal Total, decimal Vencidas, decimal ProximosSieteDias, IReadOnlyList<CuentaPorPagarDto> Pendientes, IReadOnlyList<PagoSuplidorDto> Pagos);

public sealed record CategoriaGastoDto(Guid Id, string Nombre, int TipoBienServicio, bool Activa);

public sealed record GuardarCategoriaGastoDto(string Nombre, int TipoBienServicio, bool Activa);

public sealed record RegistrarGastoDto(
    Guid CategoriaId,
    string Descripcion,
    string? ProveedorNombre,
    string? ProveedorDocumento,
    ComprobanteCompra Comprobante,
    string? Ncf,
    decimal Subtotal,
    decimal Itbis,
    MetodoPagoGasto Metodo,
    Guid? SuplidorId,
    DateOnly? Vencimiento);

public sealed record ClasificarGastoDto(
    Guid CategoriaId, string Descripcion, string? ProveedorNombre, string? ProveedorDocumento, ComprobanteCompra Comprobante, string? Ncf, decimal Subtotal, decimal Itbis);

public sealed record GastoDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string? Categoria, string Descripcion, string? Proveedor, ComprobanteCompra Comprobante, string? Ncf,
    string? ENcf, decimal Subtotal, decimal Itbis, decimal Total, MetodoPagoGasto Metodo, int NumeroCaja, bool PorClasificar, string Usuario);

public sealed record GastosPorCategoriaDto(string Categoria, int Cantidad, decimal Total);

/// <param name="Subtotal">Sin ITBIS. Con devolución de mercancía puede ir en 0: se toma la suma de las líneas.</param>
public sealed record RegistrarNotaSuplidorDto(
    Guid SuplidorId, TipoNotaSuplidor Tipo, string Ncf, string NcfModificado, DateOnly FechaComprobante, int TipoBienServicio,
    decimal Subtotal, decimal Itbis, string Motivo, Guid? AlmacenId, IReadOnlyList<DatosLineaDevolucionCompra> Lineas);

public sealed record NotaSuplidorDto(
    Guid Id, string Numero, TipoNotaSuplidor Tipo, DateTimeOffset Fecha, string Suplidor, string Ncf, string NcfModificado,
    decimal Subtotal, decimal Itbis, decimal Total, string Motivo, string Usuario, int LineasDevueltas);

public sealed record ResumenGastosDto(decimal Total, int PorClasificar, IReadOnlyList<GastosPorCategoriaDto> PorCategoria, IReadOnlyList<GastoDto> Gastos);

// ---------- Comprobantes que emite el servidor ----------

public sealed record EmisorServidorDto(string Rnc, string Nombre, string? NombreComercial, string Direccion, string? Telefono);

public sealed record ComprobanteServidorDto(string Xml, string CodigoSeguridad, DateTimeOffset FechaFirma);
