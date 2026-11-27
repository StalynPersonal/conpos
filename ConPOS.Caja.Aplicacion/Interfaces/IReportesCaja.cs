using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;

namespace ConPOS.Caja.Aplicacion.Interfaces;

public enum TipoReporteCaja
{
    VentasPorDia = 1,
    VentasPorProducto = 2,
    VentasPorFormaPago = 3,
    VentasPorCajero = 4,
    Abonos = 5,
    MovimientosDeCaja = 6,
    Turnos = 7,
    Promociones = 8,
}

public sealed record DefinicionReporteCaja(TipoReporteCaja Tipo, string Nombre, string Descripcion);

/// <summary>
/// Reportes con los datos LOCALES de la caja (flujo 3.22): funcionan sin conexión y siempre advierten que son solo de
/// esta caja y cuántas operaciones faltan por enviar. Los consolidados están en el panel del servidor.
/// </summary>
public interface IReportesCaja
{
    IReadOnlyList<DefinicionReporteCaja> Catalogo { get; }

    Task<DocumentoReporte> GenerarAsync(TipoReporteCaja tipo, DateOnly desde, DateOnly hasta, CancellationToken cancellationToken);

    /// <summary>Guarda el reporte en Excel o PDF en la carpeta de documentos de la caja y devuelve la ruta del archivo.</summary>
    Task<string> ExportarAsync(TipoReporteCaja tipo, DateOnly desde, DateOnly hasta, bool pdf, CancellationToken cancellationToken);
}

/// <summary>Consultas de solo lectura sobre la base local (instantes en UTC).</summary>
public interface IConsultasLocales
{
    /// <summary>Ventas con sus líneas y pagos.</summary>
    Task<IReadOnlyList<Venta>> VentasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);

    /// <summary>Devoluciones con sus líneas.</summary>
    Task<IReadOnlyList<Devolucion>> DevolucionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);

    Task<IReadOnlyList<Abono>> AbonosAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<MovimientoCaja>> MovimientosCajaAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<Turno>> TurnosAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
}

/// <summary>Abre un archivo o carpeta con el programa predeterminado de Windows.</summary>
public interface IExploradorArchivos
{
    void Abrir(string ruta);
}
