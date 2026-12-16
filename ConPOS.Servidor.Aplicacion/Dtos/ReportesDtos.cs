using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Servidor.Aplicacion.Dtos;

public enum TipoReporte
{
    VentasPorPeriodo = 1,
    VentasPorProducto = 2,
    MargenPorCategoria = 3,
    VentasPorCajero = 4,
    VentasPorCaja = 5,
    VentasPorListaPrecio = 6,
    VentasPorFormaPago = 7,
    Promociones = 8,
    ComprasPorSuplidor = 10,
    InventarioValorizado = 20,
    Reposicion = 21,
    MovimientosInventario = 22,
    CierresDeCaja = 30,
    CuentasPorCobrar = 40,
    CuentasPorPagar = 41,
    Gastos = 42,
    PuntosFidelidad = 43,
    ComprobantesFiscales = 50,
    Sincronizacion = 60,
}

public enum AgrupacionPeriodo
{
    Dia = 1,
    Mes = 2,
}

public enum FormatoExportacion
{
    Excel = 1,
    Pdf = 2,
}

/// <param name="Grafico">Si el visor dibuja el gráfico de la primera sección (se apaga en listados largos: productos, inventario...).</param>
/// <param name="UsaFiltroCodigo">Si ofrece un campo para filtrar por código de producto (vacío = todos).</param>
public sealed record DefinicionReporteDto(
    TipoReporte Tipo, string Grupo, string Nombre, string Descripcion, bool UsaPeriodo = true, bool UsaAgrupacion = false, bool UsaAlmacen = false,
    bool UsaSucursal = false, bool Grafico = true, bool UsaFiltroCodigo = false);

/// <param name="Desde">Primer día (incluido), en hora dominicana.</param>
/// <param name="Hasta">Último día (incluido).</param>
/// <param name="CodigoProducto">Filtra "Ventas por producto" por código (contiene, sin distinguir mayúsculas). Vacío = todos.</param>
/// <param name="IncluirCostos">
/// Si el reporte muestra las columnas de costo, ganancia y margen. Lo fija quien pide el reporte según el permiso
/// <c>reportes.costos</c>; si es <c>false</c>, esas columnas se quitan en el servidor (al ver y al exportar).
/// </param>
public sealed record SolicitudReporteDto(
    TipoReporte Tipo, DateOnly Desde, DateOnly Hasta, AgrupacionPeriodo Agrupacion = AgrupacionPeriodo.Dia, Guid? AlmacenId = null,
    Guid? SucursalId = null, string? CodigoProducto = null, bool IncluirCostos = true);

public sealed record ArchivoDto(string Nombre, string TipoContenido, byte[] Contenido);

// ---------- Filas que devuelven las consultas de Infraestructura ----------

/// <param name="Venta">Base imponible (sin ITBIS, después del descuento).</param>
/// <param name="Costo">Costo de lo vendido: costo promedio del movimiento de inventario × cantidad base.</param>
/// <param name="DescuentoPromocion">Descuento de la promoción de línea (con ITBIS).</param>
/// <param name="DescuentoFactura">Parte de la línea en la promoción por monto de factura (con ITBIS).</param>
public sealed record LineaVendidaFila(
    DateTimeOffset Fecha, int NumeroCaja, string Usuario, Guid ProductoId, string Codigo, string Descripcion, string Categoria, string? ListaPrecio,
    string? Etiqueta, decimal CantidadBase, decimal Venta, decimal Itbis, decimal Total, decimal Costo,
    Guid VentaId = default, decimal DescuentoPromocion = 0, string? PromocionNombre = null, decimal DescuentoFactura = 0, string? PromocionFacturaNombre = null);

public sealed record PagoFila(MetodoPago Metodo, decimal Monto);

public sealed record VentaFila(
    Guid Id, DateTimeOffset Fecha, int NumeroCaja, string Usuario, string? ClienteDocumento, TipoComprobanteFiscal Tipo, string? ENcf,
    decimal Itbis, decimal Total, decimal Cambio, IReadOnlyList<PagoFila> Pagos)
{
    public decimal Base => Total - Itbis;
}

public sealed record LineaDevueltaFila(Guid ProductoId, string Codigo, string Descripcion, string Categoria, decimal CantidadBase, decimal Venta, decimal Costo);

public sealed record DevolucionFila(
    DateTimeOffset Fecha, int NumeroCaja, string Usuario, string? ClienteDocumento, string? ENcf, string ENcfOriginal, FormaReembolso Forma,
    decimal Itbis, decimal Total, IReadOnlyList<LineaDevueltaFila> Lineas)
{
    public decimal Base => Total - Itbis;
}

public sealed record ExistenciaFila(string Almacen, string Codigo, string Producto, string Categoria, decimal Cantidad, decimal CostoPromedio, decimal StockMinimo);

public sealed record ComponenteKitFila(string Codigo, string Producto, decimal Cantidad);

public sealed record KitFila(string Codigo, string Producto, decimal StockMinimo, IReadOnlyList<ComponenteKitFila> Componentes);

public sealed record MovimientosPorTipoFila(TipoMovimiento Tipo, int Movimientos, decimal Unidades, decimal Valor);

public sealed record CierreFila(
    int NumeroCaja, string Cajero, DateTimeOffset Apertura, DateTimeOffset? Cierre, decimal Fondo, decimal? Vendido, decimal? Esperado, decimal? Contado,
    decimal? Diferencia, string? Motivo);

public sealed record ComprobantesFila(TipoComprobanteFiscal Tipo, EstadoFiscal Estado, int Cantidad, decimal Monto);
