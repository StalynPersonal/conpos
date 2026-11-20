using System.Security.Claims;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Inicio y cierre de sesión del panel de administración (cookie).</summary>
public sealed class CuentaEndpoints : IEndpointModule
{
    public const string RutaEntrar = "/cuenta/entrar";
    public const string RutaSalir = "/cuenta/salir";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPost(RutaEntrar, Entrar).DisableAntiforgery().ExcludeFromDescription();
        app.MapGet(RutaSalir, (Delegate)Salir).ExcludeFromDescription();
    }

    private static async Task<IResult> Entrar(
        HttpContext http,
        IAutenticacionService autenticacion,
        [FromForm] string? usuario,
        [FromForm] string? contrasena,
        [FromForm] string? returnUrl,
        CancellationToken cancellationToken)
    {
        var autenticado = await autenticacion.AutenticarAsync(usuario ?? string.Empty, contrasena ?? string.Empty, cancellationToken);
        if (autenticado is null)
        {
            return Results.Redirect($"{RutaEntrar}?error=1&returnUrl={Uri.EscapeDataString(returnUrl ?? "/admin")}");
        }

        var reclamos = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, autenticado.Id.ToString()),
            new(ClaimTypes.Name, autenticado.NombreUsuario),
            new(ClaimTypes.GivenName, autenticado.NombreCompleto),
            new(ClaimTypes.Role, autenticado.Rol),
        };
        reclamos.AddRange(autenticado.Permisos.Select(p => new Claim(ReclamosConPOS.Permiso, p)));

        await http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(reclamos, CookieAuthenticationDefaults.AuthenticationScheme)));

        // Solo redirecciones locales, para evitar redirección abierta.
        var destino = !string.IsNullOrEmpty(returnUrl) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//") ? returnUrl : "/admin";
        return Results.Redirect(destino);
    }

    private static async Task<IResult> Salir(HttpContext http)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Redirect(RutaEntrar);
    }
}
