using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Descarga de la plantilla de importación de productos (sesión del panel con permiso de productos).</summary>
public sealed class ProductosEndpoints : IEndpointModule
{
    public const string RutaPlantilla = "/admin/productos/plantilla";
    public const string RutaImagen = "/admin/productos/{id:guid}/imagen";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet(RutaPlantilla, async (IImportacionProductosService importacion, CancellationToken cancellationToken) =>
            {
                var archivo = await importacion.PlantillaAsync(cancellationToken);
                return Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
            })
            .RequireAuthorization(Permisos.ProductosGestionar)
            .ExcludeFromDescription();

        // Miniatura del producto para el listado del panel. Cacheable un rato: cambia poco y el listado recarga a menudo.
        app.MapGet(RutaImagen, async (Guid id, IProductoImagenService imagenes, HttpContext contexto, CancellationToken cancellationToken) =>
            {
                var imagen = await imagenes.ObtenerAsync(id, cancellationToken);
                if (imagen is null)
                {
                    return Results.NotFound();
                }

                contexto.Response.Headers.CacheControl = "private, max-age=30";
                return Results.File(imagen.Datos, imagen.ContentType);
            })
            .RequireAuthorization(Permisos.ProductosGestionar)
            .ExcludeFromDescription();
    }
}
