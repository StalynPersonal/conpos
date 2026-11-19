using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConPOS.Servidor.WebApi.Endpoints;

public sealed class SistemaEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(RutasApi.Sistema).WithTags("Sistema");

        grupo.MapGet("/estado", ObtenerEstado)
            .WithName("ObtenerEstadoSistema")
            .WithSummary("Versión, versión mínima de caja y hora del servidor");
    }

    private static async Task<Ok<EstadoServidorResponse>> ObtenerEstado(
        ISistemaService servicio,
        CancellationToken cancellationToken)
    {
        var estado = await servicio.ObtenerEstadoAsync(cancellationToken);

        return TypedResults.Ok(new EstadoServidorResponse(
            estado.Version,
            estado.VersionMinimaCaja,
            estado.HoraServidor,
            estado.Ambiente));
    }
}
