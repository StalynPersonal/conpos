using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Reportes consolidados del servidor (flujo 3.22) y formatos 606/607 de la DGII.</summary>
public interface IReportesService
{
    IReadOnlyList<DefinicionReporteDto> Catalogo { get; }

    /// <summary>
    /// El reporte con sus secciones. Si hay cajas con operaciones sin sincronizar, lo advierte
    /// ("Faltan datos de Caja 2 (última sincronización: hace 3 h)").
    /// </summary>
    Task<DocumentoReporte> GenerarAsync(SolicitudReporteDto solicitud, CancellationToken cancellationToken);

    Task<ArchivoDto> ExportarAsync(SolicitudReporteDto solicitud, FormatoExportacion formato, CancellationToken cancellationToken);

    /// <summary>Compras y gastos con comprobante fiscal del mes, en el formato de envío de la DGII.</summary>
    Task<ArchivoDto> Generar606Async(int anio, int mes, CancellationToken cancellationToken);

    /// <summary>Comprobantes de venta (e-CF) y notas de crédito del mes, en el formato de envío de la DGII.</summary>
    Task<ArchivoDto> Generar607Async(int anio, int mes, CancellationToken cancellationToken);
}

/// <summary>Consultas de solo lectura para los reportes (las implementa Infraestructura). Los instantes van en UTC.</summary>
public interface IConsultasReportes
{
    Task<IReadOnlyList<LineaVendidaFila>> LineasVendidasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<VentaFila>> VentasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<DevolucionFila>> DevolucionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecepcionCompra>> RecepcionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);

    /// <summary>Recepciones cuyo comprobante del suplidor (o E41) tiene fecha dentro del período (para el 606).</summary>
    Task<IReadOnlyList<RecepcionCompra>> RecepcionesPorFechaComprobanteAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken);

    Task<IReadOnlyList<Gasto>> GastosAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExistenciaFila>> ExistenciasAsync(Guid? almacenId, CancellationToken cancellationToken);

    /// <summary>Kits activos con sus componentes (por código, para cruzarlos con las existencias).</summary>
    Task<IReadOnlyList<KitFila>> KitsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<MovimientosPorTipoFila>> MovimientosPorTipoAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<CierreFila>> CierresAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<ComprobantesFila>> ComprobantesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
}
