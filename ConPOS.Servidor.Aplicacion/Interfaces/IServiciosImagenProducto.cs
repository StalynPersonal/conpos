using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>
/// Imagen del producto (POS táctil). Va en tabla aparte con su propia versión, así baja a las cajas
/// solo cuando se gestiona la imagen, sin arrastrar el producto. Los bytes llegan ya redimensionados (panel).
/// </summary>
public interface IProductoImagenService
{
    /// <summary>La imagen vigente del producto, o null si no tiene.</summary>
    Task<ImagenProductoDto?> ObtenerAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>Pone o reemplaza la imagen del producto (reactiva la que estaba quitada).</summary>
    Task EstablecerAsync(Guid productoId, byte[] datos, string contentType, int ancho, int alto, CancellationToken cancellationToken);

    /// <summary>
    /// Pone o reemplaza la imagen desde el archivo que sube el panel: la redimensiona a ≤400px y la recodifica antes de guardarla.
    /// </summary>
    Task EstablecerDesdeArchivoAsync(Guid productoId, byte[] bytesArchivo, CancellationToken cancellationToken);

    /// <summary>Quita la imagen del producto (borrado lógico; la caja la elimina al sincronizar).</summary>
    Task QuitarAsync(Guid productoId, CancellationToken cancellationToken);
}
