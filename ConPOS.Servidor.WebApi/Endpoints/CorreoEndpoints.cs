using System.Security.Claims;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Correo saliente pedido por las cajas: la factura en PDF a un cliente.</summary>
public sealed class CorreoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost(RutasApi.CorreoDocumento, EnviarAsync)
            .WithTags("Correo")
            .RequireAuthorization(ReclamosConPOS.PoliticaTerminal)
            .WithSummary("Envía por correo el PDF que manda la caja (con el servidor de correo del panel)");
    }

    private static async Task<NoContent> EnviarAsync(
        EnviarCorreoRequest request, ClaimsPrincipal usuario, ITerminalService terminales, ICorreoService correo, CancellationToken cancellationToken)
    {
        byte[] contenido;
        try
        {
            contenido = Convert.FromBase64String(request.ContenidoBase64);
        }
        catch (FormatException)
        {
            throw new DominioException("El documento llegó dañado.");
        }

        var terminalId = Guid.Parse(usuario.FindFirstValue(ReclamosConPOS.Terminal)!);
        var numero = (await terminales.ListarAsync(cancellationToken)).FirstOrDefault(t => t.Id == terminalId)?.Numero;
        await correo.EnviarDocumentoAsync(
            new EnviarDocumentoCorreoDto(request.Destino, request.Asunto, request.Cuerpo, request.NombreArchivo, contenido, numero), cancellationToken);
        return TypedResults.NoContent();
    }
}
