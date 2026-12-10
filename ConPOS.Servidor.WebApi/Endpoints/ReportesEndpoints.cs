using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Descargas de reportes del panel (sesión con cookie y permiso de reportes): Excel, PDF y formatos 606/607.</summary>
public sealed class ReportesEndpoints : IEndpointModule
{
    public const string RutaExportar = "/reportes/exportar";
    public const string RutaDgii = "/reportes/dgii";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(string.Empty).RequireAuthorization(Permisos.ReportesExportar).ExcludeFromDescription();
        grupo.MapGet(RutaExportar, ExportarAsync);
        grupo.MapGet(RutaDgii + "/{formato}", DgiiAsync);
    }

    private static async Task<IResult> ExportarAsync(
        HttpContext contexto, IReportesService reportes, int tipo, string? formato, DateOnly desde, DateOnly hasta, int? agrupacion, Guid? almacen,
        Guid? sucursal, string? codigo, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined((TipoReporte)tipo))
        {
            return Results.NotFound();
        }

        // Los costos y márgenes solo salen a quien tiene reportes.costos (autoritativo: del usuario, no de la URL).
        var permisos = contexto.User.Claims.Where(c => c.Type == ReclamosConPOS.Permiso).Select(c => c.Value);
        var incluirCostos = Permisos.Satisface(permisos, Permisos.ReportesCostos);
        var solicitud = new SolicitudReporteDto((TipoReporte)tipo, desde, hasta, (AgrupacionPeriodo)(agrupacion ?? 1), almacen, sucursal, codigo, incluirCostos);
        try
        {
            var archivo = await reportes.ExportarAsync(solicitud, formato == "pdf" ? FormatoExportacion.Pdf : FormatoExportacion.Excel, cancellationToken);
            return Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
        }
        catch (DominioException ex)
        {
            return Results.BadRequest(ex.Message);
        }
    }

    private static async Task<IResult> DgiiAsync(IReportesService reportes, string formato, int anio, int mes, CancellationToken cancellationToken)
    {
        try
        {
            var archivo = formato switch
            {
                "606" => await reportes.Generar606Async(anio, mes, cancellationToken),
                "607" => await reportes.Generar607Async(anio, mes, cancellationToken),
                _ => null,
            };
            return archivo is null ? Results.NotFound() : Results.File(archivo.Contenido, archivo.TipoContenido, archivo.Nombre);
        }
        catch (DominioException ex)
        {
            return Results.BadRequest(ex.Message);
        }
    }
}
