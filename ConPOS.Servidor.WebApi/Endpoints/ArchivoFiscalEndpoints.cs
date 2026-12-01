using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Descarga del archivo de e-CF (XML firmados) en .zip por rango de fechas, para la conservación legal.</summary>
public sealed class ArchivoFiscalEndpoints : IEndpointModule
{
    public const string RutaDescarga = "/archivo-ecf/descargar";

    public void MapEndpoints(IEndpointRouteBuilder app) =>
        app.MapGet(RutaDescarga, DescargarAsync)
            .RequireAuthorization(Permisos.AdminConfiguracion)
            .ExcludeFromDescription();

    private static async Task<IResult> DescargarAsync(
        IArchivoFiscalService archivo, DateOnly desde, DateOnly hasta, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await archivo.ExportarZipAsync(desde, hasta, cancellationToken);
            return Results.File(bytes, "application/zip", $"ecf-{desde:yyyyMMdd}-{hasta:yyyyMMdd}.zip");
        }
        catch (DominioException ex)
        {
            return Results.BadRequest(ex.Message);
        }
    }
}
