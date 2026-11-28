using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Activar y desactivar usuarios desde el panel sin que nadie se quede fuera.</summary>
public sealed class UsuariosEstadoTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<IReadOnlyList<UsuarioDto>> UsuariosAsync() =>
        servidor.EjecutarAsync<IUsuarioService, IReadOnlyList<UsuarioDto>>(s => s.ListarAsync(CancellationToken.None));

    [Fact]
    public async Task El_unico_administrador_no_se_desactiva_pero_un_cajero_si()
    {
        var roles = await servidor.EjecutarAsync<IUsuarioService, IReadOnlyList<RolDto>>(s => s.ListarRolesAsync(CancellationToken.None));
        var cajero = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.CrearAsync(
            new CrearUsuarioDto("cajero.estado", "Cajero Estado", "Cajero123", roles.Single(r => r.Nombre == Rol.Cajero).Id, null), CancellationToken.None));
        var admin = (await UsuariosAsync()).Single(u => u.NombreUsuario == ServidorPruebas.AdminUsuario);

        var error = await Assert.ThrowsAsync<DominioException>(() =>
            servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(admin.Id, false, CancellationToken.None)));
        Assert.Contains("único administrador", error.Message);
        Assert.True((await UsuariosAsync()).Single(u => u.Id == admin.Id).Activo);

        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(cajero.Id, false, CancellationToken.None));
        Assert.False((await UsuariosAsync()).Single(u => u.Id == cajero.Id).Activo);
        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(cajero.Id, true, CancellationToken.None));
        Assert.True((await UsuariosAsync()).Single(u => u.Id == cajero.Id).Activo);

        // Con un segundo administrador activo, el primero ya se puede desactivar (y se vuelve a activar).
        var otro = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.CrearAsync(
            new CrearUsuarioDto("admin.dos", "Admin Dos", "Admin12345", roles.Single(r => r.Nombre == Rol.Administrador).Id, null), CancellationToken.None));
        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(admin.Id, false, CancellationToken.None));
        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(admin.Id, true, CancellationToken.None));
        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(otro.Id, false, CancellationToken.None));
    }
}
