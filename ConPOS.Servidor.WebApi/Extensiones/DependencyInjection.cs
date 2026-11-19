using ConPOS.Servidor.Interfaz.Layout;
using ConPOS.Servidor.WebApi.Componentes;
using ConPOS.Servidor.WebApi.Endpoints;
using ConPOS.Servidor.WebApi.Middlewares;
using Microsoft.Extensions.FileProviders;
using MudBlazor.Services;
using Scalar.AspNetCore;
using Serilog;

namespace ConPOS.Servidor.WebApi.Extensiones;

public static class DependencyInjection
{
    public static IServiceCollection AddPresentation(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<ManejadorGlobalExcepciones>();
        services.AddOpenApi();

        // Panel de administración (Blazor Server + MudBlazor) en /admin
        services.AddRazorComponents().AddInteractiveServerComponents();
        services.AddMudServices();

        return services;
    }

    public static WebApplication UsePresentation(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseSerilogRequestLogging();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.MapScalarApiReference();
        }

        app.UseCarpetaActualizaciones();
        app.UseAntiforgery();
        app.MapStaticAssets();

        app.MapEndpointModules();
        app.MapGet("/", () => Results.Redirect("/admin")).ExcludeFromDescription();
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode()
            .AddAdditionalAssemblies(typeof(AdminLayout).Assembly);

        return app;
    }

    /// <summary>
    /// Publica en /actualizaciones la carpeta con las versiones de la caja (Velopack),
    /// para que las cajas se actualicen desde el servidor local.
    /// </summary>
    private static void UseCarpetaActualizaciones(this WebApplication app)
    {
        var ruta = app.Configuration["Actualizaciones:Ruta"];
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return;
        }

        var rutaCompleta = Path.IsPathRooted(ruta) ? ruta : Path.Combine(app.Environment.ContentRootPath, ruta);
        Directory.CreateDirectory(rutaCompleta);

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(rutaCompleta),
            RequestPath = "/actualizaciones",
            ServeUnknownFileTypes = true,
        });
    }
}
