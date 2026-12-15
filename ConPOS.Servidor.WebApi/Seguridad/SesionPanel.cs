using System.Security.Claims;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

namespace ConPOS.Servidor.WebApi.Seguridad;

/// <summary>
/// Sesión del panel: los reclamos salen del usuario y se vuelven a comprobar mientras la sesión sigue abierta,
/// para que desactivar un usuario o cambiar su rol surta efecto en un minuto, no al vencer la cookie (10 h).
/// </summary>
public static class SesionPanel
{
    /// <summary>Cada cuánto se comprueba el usuario (en cada petición HTTP y en el circuito de Blazor).</summary>
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(1);

    private const string ClaveRevisadoEn = "conpos.revisadoEn";

    public static ClaimsPrincipal Principal(UsuarioAutenticadoDto usuario)
    {
        var reclamos = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new(ClaimTypes.Name, usuario.NombreUsuario),
            new(ClaimTypes.GivenName, usuario.NombreCompleto),
            new(ClaimTypes.Role, usuario.Rol),
        };
        reclamos.AddRange(usuario.Permisos.Select(p => new Claim(ReclamosConPOS.Permiso, p)));
        return new ClaimsPrincipal(new ClaimsIdentity(reclamos, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    /// <summary>Los datos actuales del usuario de la sesión; <c>null</c> si ya no puede entrar.</summary>
    public static async Task<UsuarioAutenticadoDto?> VigenteAsync(ClaimsPrincipal principal, IServiceProvider servicios, CancellationToken ct)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
        {
            return null;
        }

        await using var alcance = servicios.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<IAutenticacionService>().VigenteAsync(id, ct);
    }

    /// <summary>La sesión refleja exactamente al usuario actual (mismo nombre, rol y permisos).</summary>
    public static bool Coincide(ClaimsPrincipal principal, UsuarioAutenticadoDto usuario) =>
        principal.FindFirstValue(ClaimTypes.Name) == usuario.NombreUsuario
        && principal.FindFirstValue(ClaimTypes.GivenName) == usuario.NombreCompleto
        && principal.FindFirstValue(ClaimTypes.Role) == usuario.Rol
        && principal.FindAll(ReclamosConPOS.Permiso).Select(c => c.Value).ToHashSet().SetEquals(usuario.Permisos);

    /// <summary>Peticiones HTTP: se cierra la sesión del usuario desactivado y se actualizan los permisos cambiados.</summary>
    public static async Task ValidarCookieAsync(CookieValidatePrincipalContext contexto)
    {
        if (contexto.Principal is not { } principal)
        {
            return;
        }

        var reloj = contexto.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
        var ahora = reloj.GetUtcNow();
        if (contexto.Properties.Items.TryGetValue(ClaveRevisadoEn, out var texto)
            && DateTimeOffset.TryParse(texto, out var revisado) && ahora - revisado < Intervalo)
        {
            return;
        }

        var usuario = await VigenteAsync(principal, contexto.HttpContext.RequestServices, contexto.HttpContext.RequestAborted);
        if (usuario is null)
        {
            contexto.RejectPrincipal();
            await contexto.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        if (!Coincide(principal, usuario))
        {
            contexto.ReplacePrincipal(Principal(usuario));
        }

        contexto.Properties.Items[ClaveRevisadoEn] = ahora.ToString("O");
        contexto.ShouldRenew = true;
    }
}

/// <summary>
/// Circuito de Blazor (la pestaña abierta no hace peticiones HTTP): cada minuto se comprueba el usuario y,
/// si fue desactivado o cambió su rol, la pantalla pasa a "sin sesión" y debe volver a entrar.
/// </summary>
public sealed class RevalidadorSesionPanel(ILoggerFactory registros, IServiceProvider servicios)
    : RevalidatingServerAuthenticationStateProvider(registros)
{
    protected override TimeSpan RevalidationInterval => SesionPanel.Intervalo;

    protected override async Task<bool> ValidateAuthenticationStateAsync(AuthenticationState estado, CancellationToken cancellationToken) =>
        await SesionPanel.VigenteAsync(estado.User, servicios, cancellationToken) is { } usuario
        && SesionPanel.Coincide(estado.User, usuario);
}
