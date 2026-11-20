using System.Security.Claims;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.AspNetCore.Components.Authorization;

namespace ConPOS.Servidor.WebApi.Seguridad;

/// <summary>
/// Usuario de la operación: en peticiones HTTP sale del HttpContext (cookie o JWT de caja);
/// en el panel Blazor (circuito interactivo) sale del AuthenticationStateProvider.
/// </summary>
internal sealed class UsuarioActual(IHttpContextAccessor httpContextAccessor, IServiceProvider servicios) : IUsuarioActual
{
    public async Task<UsuarioActualInfo> ObtenerAsync(CancellationToken cancellationToken)
    {
        var principal = httpContextAccessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            principal = await DesdeBlazorAsync();
        }

        if (principal?.Identity?.IsAuthenticated != true)
        {
            return new UsuarioActualInfo(null, null);
        }

        var terminal = principal.FindFirstValue(ReclamosConPOS.Terminal);
        return new UsuarioActualInfo(
            terminal is null ? principal.Identity.Name : null,
            Guid.TryParse(terminal, out var id) ? id : null);
    }

    private async Task<ClaimsPrincipal?> DesdeBlazorAsync()
    {
        var proveedor = servicios.GetService<AuthenticationStateProvider>();
        if (proveedor is null)
        {
            return null;
        }

        try
        {
            return (await proveedor.GetAuthenticationStateAsync()).User;
        }
        catch (InvalidOperationException)
        {
            // Fuera de un circuito Blazor el proveedor no está inicializado.
            return null;
        }
    }
}
