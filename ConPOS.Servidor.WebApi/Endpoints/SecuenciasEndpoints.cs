using System.Security.Claims;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Asignación de secuencia e-NCF a la caja (flujo 3.12). Requiere el token de la caja.</summary>
public sealed class SecuenciasEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(RutasApi.Secuencias)
            .WithTags("Secuencias e-NCF")
            .RequireAuthorization(ReclamosConPOS.PoliticaTerminal);

        grupo.MapGet("/", Obtener)
            .WithSummary("Bloques de e-NCF activos de la caja y los parámetros de asignación que le aplican");

        grupo.MapPost("/solicitar", Solicitar)
            .WithSummary("La caja pide un bloque nuevo de un tipo; repetir la misma solicitud devuelve la misma asignación");
    }

    private static async Task<Ok<SecuenciasCajaResponse>> Obtener(ClaimsPrincipal usuario, ISecuenciaService servicio, CancellationToken cancellationToken)
    {
        var datos = await servicio.ObtenerParaCajaAsync(TerminalId(usuario), cancellationToken);
        return TypedResults.Ok(new SecuenciasCajaResponse(
            datos.Asignaciones.Select(Mapear).ToList(),
            datos.Parametros.Select(p => new ParametroSecuenciaSync((int)p.Tipo, p.Habilitado, p.Cantidad, p.Umbral)).ToList(),
            datos.UltimosNumeros is { } n ? new NumerosCajaSync(n.Venta, n.Abono, n.Cotizacion, n.Devolucion, n.Turno, n.Conduce) : null));
    }

    private static async Task<Ok<SolicitarSecuenciaResponse>> Solicitar(
        SolicitarSecuenciaRequest request, ClaimsPrincipal usuario, ISecuenciaService servicio, CancellationToken cancellationToken)
    {
        var resultado = await servicio.SolicitarAsync(
            TerminalId(usuario), new SolicitudSecuenciaDto(request.SolicitudId, (TipoComprobanteFiscal)request.Tipo, request.Restantes), cancellationToken);
        return TypedResults.Ok(new SolicitarSecuenciaResponse(resultado.Asignacion is { } a ? Mapear(a) : null, resultado.Error));
    }

    private static AsignacionSecuenciaSync Mapear(AsignacionCajaDto a) => new(a.Id, (int)a.Tipo, a.Desde, a.Hasta, a.Vencimiento, a.UltimaUsada);

    private static Guid TerminalId(ClaimsPrincipal usuario) => Guid.Parse(usuario.FindFirstValue(ReclamosConPOS.Terminal)!);
}
