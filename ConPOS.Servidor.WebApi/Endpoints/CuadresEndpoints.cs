using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Descarga del comprobante de cuadre de caja (sesión del panel con permiso de cuadres).</summary>
public sealed class CuadresEndpoints : IEndpointModule
{
    public const string RutaComprobante = "/admin/cuadres/comprobante";

    public void MapEndpoints(IEndpointRouteBuilder app) =>
        app.MapGet($"{RutaComprobante}/{{turnoId:guid}}",
            async (Guid turnoId, ICuadreService cuadres, CancellationToken cancellationToken) =>
            {
                var archivo = await cuadres.ComprobanteCuadreAsync(turnoId, cancellationToken);
                return archivo is null
                    ? Results.NotFound()
                    : Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
            })
            .RequireAuthorization(Permisos.CuadrarCajas)
            .ExcludeFromDescription();
}
