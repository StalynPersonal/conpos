using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class ProductoImagenService(
    IProductoImagenRepository imagenes,
    IProductoRepository productos,
    IUnidadDeTrabajo unidadDeTrabajo) : IProductoImagenService
{
    public async Task<ImagenProductoDto?> ObtenerAsync(Guid productoId, CancellationToken cancellationToken)
    {
        var imagen = await imagenes.ObtenerPorProductoAsync(productoId, cancellationToken);
        return imagen is null or { Eliminado: true }
            ? null
            : new ImagenProductoDto(imagen.ProductoId, imagen.Datos, imagen.ContentType, imagen.Ancho, imagen.Alto);
    }

    public async Task EstablecerAsync(Guid productoId, byte[] datos, string contentType, int ancho, int alto, CancellationToken cancellationToken)
    {
        if (await productos.ObtenerPorIdAsync(productoId, cancellationToken) is null)
        {
            throw new DominioException("El producto no existe.");
        }

        var imagen = await imagenes.ObtenerPorProductoAsync(productoId, cancellationToken);
        if (imagen is null)
        {
            imagen = new ProductoImagen(productoId, datos, contentType, ancho, alto);
            imagenes.Agregar(imagen);
        }
        else
        {
            imagen.Reemplazar(datos, contentType, ancho, alto);
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task QuitarAsync(Guid productoId, CancellationToken cancellationToken)
    {
        var imagen = await imagenes.ObtenerPorProductoAsync(productoId, cancellationToken);
        if (imagen is null or { Eliminado: true })
        {
            return;
        }

        imagen.Quitar();
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }
}
