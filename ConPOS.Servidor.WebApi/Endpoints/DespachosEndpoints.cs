using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Descarga del comprobante de entrega firmable (sesión del panel con permiso de despachos).</summary>
public sealed class DespachosEndpoints : IEndpointModule
{
    public const string RutaComprobante = "/admin/despachos/comprobante";

    public void MapEndpoints(IEndpointRouteBuilder app) =>
        app.MapGet($"{RutaComprobante}/{{conduceId:guid}}/{{secuencia:int}}",
            async (Guid conduceId, int secuencia, string? formato, IDespachoService despachos, CancellationToken cancellationToken) =>
            {
                var formatoComprobante = string.Equals(formato, "termico", StringComparison.OrdinalIgnoreCase)
                    ? FormatoComprobante.Termico
                    : FormatoComprobante.Carta;
                var archivo = await despachos.ComprobanteEntregaAsync(conduceId, secuencia, formatoComprobante, cancellationToken);
                return archivo is null
                    ? Results.NotFound()
                    : Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
            })
            .RequireAuthorization(Permisos.AdminDespachos)
            .ExcludeFromDescription();
}
