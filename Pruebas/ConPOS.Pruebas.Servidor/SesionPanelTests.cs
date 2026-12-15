using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>
/// La sesión del panel se vuelve a comprobar cada minuto: un usuario desactivado, o al que le cambian los permisos,
/// ya no sigue entrando con lo que tenía hasta que vence la cookie (10 h).
/// </summary>
public sealed class SesionPanelTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public async Task InitializeAsync() => await servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Un_usuario_desactivado_o_con_otros_permisos_ya_no_coincide_con_su_sesion()
    {
        var rol = await servidor.EjecutarAsync<IUsuarioService, RolDto>(s =>
            s.CrearRolAsync(new GuardarRolDto("Rol sesión", null, [Permisos.ProductosVer]), CancellationToken.None));
        var creado = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s =>
            s.CrearAsync(new CrearUsuarioDto("sesion.panel", "Sesión Panel", "Clave123", rol.Id, null), CancellationToken.None));

        var alEntrar = await SesionPanel.VigenteAsync(Principal(creado.Id), servidor.Services, CancellationToken.None);
        Assert.NotNull(alEntrar);
        var sesion = SesionPanel.Principal(alEntrar);
        Assert.True(SesionPanel.Coincide(sesion, (await SesionPanel.VigenteAsync(sesion, servidor.Services, CancellationToken.None))!));

        // Se le cambian los permisos al rol: la sesión abierta ya no coincide.
        await servidor.EjecutarAsync<IUsuarioService, RolDto>(s =>
            s.EditarRolAsync(rol.Id, new GuardarRolDto("Rol sesión", null, [Permisos.ProductosVer, Permisos.ProductosGestionar]), CancellationToken.None));
        var conOtrosPermisos = await SesionPanel.VigenteAsync(sesion, servidor.Services, CancellationToken.None);
        Assert.False(SesionPanel.Coincide(sesion, conOtrosPermisos!));

        // Se desactiva: ya no hay usuario vigente.
        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(creado.Id, activo: false, CancellationToken.None));
        Assert.Null(await SesionPanel.VigenteAsync(sesion, servidor.Services, CancellationToken.None));
    }

    [Fact]
    public async Task El_panel_usa_el_proveedor_que_revalida_la_sesion()
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        Assert.IsType<RevalidadorSesionPanel>(alcance.ServiceProvider.GetRequiredService<AuthenticationStateProvider>());
    }

    private static System.Security.Claims.ClaimsPrincipal Principal(Guid id) =>
        SesionPanel.Principal(new UsuarioAutenticadoDto(id, "x", "x", "x", []));
}
