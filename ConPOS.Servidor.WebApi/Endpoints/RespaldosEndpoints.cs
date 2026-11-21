using System.Security.Claims;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Http.Features;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Respaldos (flujo 3.23): la caja sube la copia de su base; el panel descarga los respaldos.</summary>
public sealed class RespaldosEndpoints : IEndpointModule
{
    public const string RutaDescarga = "/respaldos/descargar";

    /// <summary>La base de una caja con años de ventas puede pasar de los 30 MB que Kestrel admite por defecto.</summary>
    private const long TamanoMaximo = 1L * 1024 * 1024 * 1024;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost(RutasApi.RespaldoTerminal, RecibirAsync)
            .RequireAuthorization(ReclamosConPOS.PoliticaTerminal)
            .WithTags("Terminales")
            .WithSummary("La caja sube la copia de su base SQLite (se conservan las últimas 7)");

        app.MapGet(RutaDescarga, DescargarAsync)
            .RequireAuthorization(Permisos.AdminConfiguracion)
            .ExcludeFromDescription();
    }

    private static async Task<IResult> RecibirAsync(HttpContext http, ClaimsPrincipal usuario, IRespaldoService respaldos, CancellationToken cancellationToken)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
        {
            limite.MaxRequestBodySize = TamanoMaximo;
        }

        try
        {
            var terminal = Guid.Parse(usuario.FindFirstValue(ReclamosConPOS.Terminal)!);
            var archivo = await respaldos.RecibirRespaldoCajaAsync(terminal, http.Request.Query["nombre"].ToString(), http.Request.Body, cancellationToken);
            return Results.Ok(new { archivo.Archivo, archivo.Bytes });
        }
        catch (DominioException ex)
        {
            return Results.BadRequest(ex.Message);
        }
    }

    private static async Task<IResult> DescargarAsync(IRespaldoService respaldos, string archivo, CancellationToken cancellationToken) =>
        await respaldos.ObtenerRutaAsync(archivo, cancellationToken) is { } ruta
            ? Results.File(ruta, "application/octet-stream", Path.GetFileName(ruta))
            : Results.NotFound();
}
