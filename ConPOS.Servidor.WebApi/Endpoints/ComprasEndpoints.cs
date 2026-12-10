using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Impresión de documentos internos de compras (orden de compra y recepción) en carta o térmico.</summary>
public sealed class ComprasEndpoints : IEndpointModule
{
    public const string RutaOrden = "/admin/compras/orden";
    public const string RutaRecepcion = "/admin/compras/recepcion";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet($"{RutaOrden}/{{ordenId:guid}}",
            async (Guid ordenId, string? formato, IComprasService compras, CancellationToken cancellationToken) =>
            {
                var archivo = await compras.ComprobanteOrdenAsync(ordenId, Formato(formato), cancellationToken);
                return archivo is null ? Results.NotFound() : Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
            })
            .RequireAuthorization(Permisos.ComprasOrdenesVer)
            .ExcludeFromDescription();

        app.MapGet($"{RutaRecepcion}/{{recepcionId:guid}}",
            async (Guid recepcionId, string? formato, IComprasService compras, CancellationToken cancellationToken) =>
            {
                var archivo = await compras.ComprobanteRecepcionAsync(recepcionId, Formato(formato), cancellationToken);
                return archivo is null ? Results.NotFound() : Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
            })
            .RequireAuthorization(Permisos.ComprasRecepcionesVer)
            .ExcludeFromDescription();
    }

    private static FormatoComprobante Formato(string? formato) =>
        string.Equals(formato, "termico", StringComparison.OrdinalIgnoreCase) ? FormatoComprobante.Termico : FormatoComprobante.Carta;
}
