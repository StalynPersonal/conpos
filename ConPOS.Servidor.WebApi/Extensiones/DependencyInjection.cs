using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Interfaz.Layout;
using ConPOS.Servidor.WebApi.Componentes;
using ConPOS.Servidor.WebApi.Endpoints;
using ConPOS.Servidor.WebApi.Middlewares;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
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
        services.AddHttpContextAccessor();
        services.AddSingleton<EstadoConfiguracionInicial>();

        services.AddSeguridad();

        // Panel de administración (Blazor Server + MudBlazor) en /admin
        services.AddRazorComponents().AddInteractiveServerComponents();
        services.AddCascadingAuthenticationState();
        services.AddScoped<AuthenticationStateProvider, RevalidadorSesionPanel>();
        services.AddMudServices();

        return services;
    }

    private static void AddSeguridad(this IServiceCollection services)
    {
        services.AddSingleton<ClaveFirmaJwt>();
        services.AddSingleton<GeneradorTokenTerminal>();
        services.AddScoped<IUsuarioActual, UsuarioActual>();
        services.AddSingleton<IProtectorSecretos, ProtectorSecretos>();

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(opciones =>
            {
                opciones.Cookie.Name = "ConPOS.Admin";
                opciones.Cookie.HttpOnly = true;
                opciones.Cookie.SameSite = SameSiteMode.Strict;
                opciones.LoginPath = CuentaEndpoints.RutaEntrar;
                opciones.LogoutPath = CuentaEndpoints.RutaSalir;
                opciones.ExpireTimeSpan = TimeSpan.FromHours(10);
                opciones.SlidingExpiration = true;
                opciones.Events.OnValidatePrincipal = SesionPanel.ValidarCookieAsync;
                // La API nunca redirige al login: responde 401/403.
                opciones.Events.OnRedirectToLogin = contexto => ResponderSiEsApi(contexto, StatusCodes.Status401Unauthorized);
                opciones.Events.OnRedirectToAccessDenied = contexto => ResponderSiEsApi(contexto, StatusCodes.Status403Forbidden);
            })
            .AddJwtBearer(ReclamosConPOS.EsquemaTerminal, _ => { });

        services.AddOptions<JwtBearerOptions>(ReclamosConPOS.EsquemaTerminal)
            .Configure<ClaveFirmaJwt>((opciones, clave) =>
            {
                opciones.MapInboundClaims = false;
                opciones.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = GeneradorTokenTerminal.Emisor,
                    ValidAudience = GeneradorTokenTerminal.Audiencia,
                    IssuerSigningKey = clave.Clave,
                    ValidateIssuerSigningKey = true,
                    ClockSkew = TimeSpan.FromMinutes(5),
                };
            });

        var autorizacion = services.AddAuthorizationBuilder()
            .AddPolicy(ReclamosConPOS.PoliticaTerminal, politica => politica
                .AddAuthenticationSchemes(ReclamosConPOS.EsquemaTerminal)
                .RequireClaim(ReclamosConPOS.Terminal));

        // Una política por permiso: [Authorize(Policy = Permisos.ProductosVer)]. Se cumple si el usuario
        // tiene el permiso exacto, alguno que lo implique ("gestionar ⇒ ver") o el heredado equivalente.
        foreach (var permiso in Permisos.Todos)
        {
            var aceptados = Permisos.Satisfacen[permiso];
            autorizacion.AddPolicy(permiso, politica => politica
                .RequireAssertion(contexto => contexto.User.Claims
                    .Any(c => c.Type == ReclamosConPOS.Permiso && aceptados.Contains(c.Value))));
        }

        // Políticas de entrada compuestas (Finanzas, Configuración): se cumplen si el usuario tiene cualquiera
        // de sus sub-áreas (o algo que la satisfaga). Cada pantalla gatea después cada sección por su permiso fino.
        foreach (var (politica, miembros) in Permisos.Grupo.Miembros)
        {
            var aceptados = miembros.SelectMany(m => Permisos.Satisfacen[m]).ToHashSet();
            autorizacion.AddPolicy(politica, p => p
                .RequireAssertion(contexto => contexto.User.Claims
                    .Any(c => c.Type == ReclamosConPOS.Permiso && aceptados.Contains(c.Value))));
        }
    }

    private static Task ResponderSiEsApi(Microsoft.AspNetCore.Authentication.RedirectContext<CookieAuthenticationOptions> contexto, int estado)
    {
        if (contexto.Request.Path.StartsWithSegments("/api"))
        {
            contexto.Response.StatusCode = estado;
        }
        else
        {
            contexto.Response.Redirect(contexto.RedirectUri);
        }

        return Task.CompletedTask;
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
        app.UseMiddleware<ConfiguracionInicialMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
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
