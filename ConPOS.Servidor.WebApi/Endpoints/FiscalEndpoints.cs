using System.Security.Claims;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Facturación electrónica desde la caja (flujo 3.10). Requiere el token de la caja.</summary>
public sealed class FiscalEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(RutasApi.Fiscal)
            .WithTags("Facturación electrónica")
            .RequireAuthorization(ReclamosConPOS.PoliticaTerminal);

        grupo.MapPost("/comprobantes", Enviar)
            .WithSummary("La caja sube sus e-CF firmados; se verifica firma, XSD y e-NCF, y quedan para enviar a la DGII");

        grupo.MapPost("/estados", Estados)
            .WithSummary("Estado ante la DGII de los comprobantes que la caja tiene pendientes");
    }

    private static async Task<Ok<EnviarComprobantesResponse>> Enviar(
        EnviarComprobantesRequest request, ClaimsPrincipal usuario, IFacturacionService servicio, CancellationToken cancellationToken)
    {
        var resultados = await servicio.RecibirAsync(TerminalId(usuario), request.Comprobantes.Select(c => new ComprobanteEntranteDto(
            c.VentaId, c.ENcf.Trim(), (TipoComprobanteFiscal)c.Tipo, c.EsResumen, c.Xml, c.XmlResumen, c.CodigoSeguridad, c.FechaFirma)).ToList(),
            cancellationToken);
        return TypedResults.Ok(new EnviarComprobantesResponse(resultados.Select(r => new ResultadoComprobanteSync(r.ENcf, r.Estado, r.Error)).ToList()));
    }

    private static async Task<Ok<EstadosFiscalesResponse>> Estados(
        EstadosFiscalesRequest request, ClaimsPrincipal usuario, IFacturacionService servicio, CancellationToken cancellationToken)
    {
        var estados = await servicio.ConsultarEstadosAsync(TerminalId(usuario), request.ENcfs, cancellationToken);
        return TypedResults.Ok(new EstadosFiscalesResponse((int)estados.Ambiente,
            estados.Estados.Select(e => new EstadoFiscalSync(e.ENcf, (int)e.Estado, e.Mensajes)).ToList()));
    }

    private static Guid TerminalId(ClaimsPrincipal usuario) => Guid.Parse(usuario.FindFirstValue(ReclamosConPOS.Terminal)!);
}
