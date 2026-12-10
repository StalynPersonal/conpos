using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Descarga de la plantilla de importación de productos (sesión del panel con permiso de productos).</summary>
public sealed class ProductosEndpoints : IEndpointModule
{
    public const string RutaPlantilla = "/admin/productos/plantilla";

    public void MapEndpoints(IEndpointRouteBuilder app) =>
        app.MapGet(RutaPlantilla, async (IImportacionProductosService importacion, CancellationToken cancellationToken) =>
            {
                var archivo = await importacion.PlantillaAsync(cancellationToken);
                return Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
            })
            .RequireAuthorization(Permisos.ProductosGestionar)
            .ExcludeFromDescription();
}
