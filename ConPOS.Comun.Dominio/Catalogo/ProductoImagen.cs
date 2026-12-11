using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Catalogo;

/// <summary>
/// Imagen de un producto para el POS táctil. Va en tabla aparte y con su propia <see cref="EntidadSincronizable.ChangeVersion"/>:
/// así la imagen solo baja a las cajas cuando se gestiona, sin arrastrar el producto (y al revés, cambiar el producto no reenvía la imagen).
/// El contenido no se audita (<see cref="INoAuditable"/>); la imagen se redimensiona al subir (panel). Una sola por producto.
/// </summary>
public sealed class ProductoImagen : EntidadSincronizable, INoAuditable
{
    /// <summary>Tope duro de bytes guardados. La imagen se redimensiona a ~400px al subir, así que queda muy por debajo.</summary>
    public const int MaximoBytes = 200_000;

    public static readonly IReadOnlySet<string> FormatosPermitidos =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    private ProductoImagen() { }

    public ProductoImagen(Guid productoId, byte[] datos, string contentType, int ancho, int alto)
    {
        ProductoId = Guardia.Id(productoId, "El producto");
        Reemplazar(datos, contentType, ancho, alto);
    }

    private ProductoImagen(Guid id) : base(id) { }

    public Guid ProductoId { get; private set; }
    public byte[] Datos { get; private set; } = [];
    public string ContentType { get; private set; } = string.Empty;
    public int Ancho { get; private set; }
    public int Alto { get; private set; }

    /// <summary>Pone o cambia la imagen; si estaba quitada (tombstone), la reactiva.</summary>
    public void Reemplazar(byte[] datos, string contentType, int ancho, int alto)
    {
        if (datos is null || datos.Length == 0)
        {
            throw new DominioException("La imagen no puede estar vacía.");
        }

        if (datos.Length > MaximoBytes)
        {
            throw new DominioException($"La imagen no puede superar {MaximoBytes / 1024} KB.");
        }

        if (!FormatosPermitidos.Contains(contentType))
        {
            throw new DominioException("Formato de imagen no permitido. Use JPG, PNG o WebP.");
        }

        if (ancho <= 0 || alto <= 0)
        {
            throw new DominioException("El ancho y el alto de la imagen deben ser mayores que cero.");
        }

        Datos = datos;
        ContentType = contentType.ToLowerInvariant();
        Ancho = ancho;
        Alto = alto;
        Restaurar();
    }

    /// <summary>Quita la imagen (borrado lógico): la caja la elimina en la próxima sincronización.</summary>
    public void Quitar() => MarcarEliminado();

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static ProductoImagen Replicar(
        Guid id, Guid productoId, byte[] datos, string contentType, int ancho, int alto, long version, bool eliminado)
    {
        var imagen = new ProductoImagen(id)
        {
            ProductoId = productoId, Datos = datos, ContentType = contentType, Ancho = ancho, Alto = alto,
        };
        imagen.EstablecerVersionReplicada(version, eliminado);
        return imagen;
    }
}
