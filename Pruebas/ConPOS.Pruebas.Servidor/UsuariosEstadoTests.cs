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
        Assert.InRange(cajero.CreadoEn, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(1));   // la lista muestra cuándo se creó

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

    [Fact]
    public async Task Se_edita_el_rol_el_pin_y_la_contrasena_y_el_pin_solo_va_en_un_rol_que_autoriza()
    {
        var roles = await servidor.EjecutarAsync<IUsuarioService, IReadOnlyList<RolDto>>(s => s.ListarRolesAsync(CancellationToken.None));
        var cajero = roles.Single(r => r.Nombre == Rol.Cajero).Id;
        var supervisor = roles.Single(r => r.Nombre == Rol.Supervisor).Id;

        // Como pasó en el manual: el supervisor quedó creado como Cajero. Con PIN ya no se puede crear así.
        var error = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.CrearAsync(
            new CrearUsuarioDto("super.mal", "Supervisor Mal", "Super123", cajero, "1234"), CancellationToken.None)));
        Assert.Contains("no autoriza", error.Message);
        var usuario = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.CrearAsync(
            new CrearUsuarioDto("super.edit", "Luis Supervisor", "Super123", cajero, null), CancellationToken.None));

        // Ponerle PIN sin cambiar el rol: rechazado. Con rol Supervisor y PIN: correcto.
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.EditarAsync(
            usuario.Id, new EditarUsuarioDto("Luis Supervisor", cajero, "1234", false, null), CancellationToken.None)));
        var editado = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.EditarAsync(
            usuario.Id, new EditarUsuarioDto("Luis A. Supervisor", supervisor, "1234", false, "Nueva456"), CancellationToken.None));
        Assert.Equal(("Luis A. Supervisor", Rol.Supervisor, true), (editado.NombreCompleto, editado.Rol, editado.TienePin));

        // La contraseña nueva entra al panel; la vieja ya no.
        Assert.NotNull(await servidor.EjecutarAsync<IAutenticacionService, UsuarioAutenticadoDto?>(s => s.AutenticarAsync("super.edit", "Nueva456", CancellationToken.None)));
        Assert.Null(await servidor.EjecutarAsync<IAutenticacionService, UsuarioAutenticadoDto?>(s => s.AutenticarAsync("super.edit", "Super123", CancellationToken.None)));

        // Vacío conserva; volver a Cajero exige quitar el PIN.
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.EditarAsync(
            usuario.Id, new EditarUsuarioDto("Luis A. Supervisor", cajero, null, false, null), CancellationToken.None)));
        var sinPin = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.EditarAsync(
            usuario.Id, new EditarUsuarioDto("Luis A. Supervisor", cajero, null, true, null), CancellationToken.None));
        Assert.Equal((Rol.Cajero, false), (sinPin.Rol, sinPin.TienePin));
    }

    [Fact]
    public async Task Al_unico_administrador_no_se_le_cambia_el_rol()
    {
        var roles = await servidor.EjecutarAsync<IUsuarioService, IReadOnlyList<RolDto>>(s => s.ListarRolesAsync(CancellationToken.None));
        var usuarios = await UsuariosAsync();
        var administrador = roles.Single(r => r.Nombre == Rol.Administrador).Id;
        if (usuarios.Count(u => u.Activo && u.RolId == administrador) > 1)
        {
            return;   // otra prueba de esta clase dejó un segundo administrador activo
        }

        var admin = usuarios.Single(u => u.NombreUsuario == ServidorPruebas.AdminUsuario);
        var error = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.EditarAsync(
            admin.Id, new EditarUsuarioDto(admin.NombreCompleto, roles.Single(r => r.Nombre == Rol.Cajero).Id, null, false, null), CancellationToken.None)));
        Assert.Contains("único administrador", error.Message);

        // El nombre sí se puede cambiar.
        var renombrado = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.EditarAsync(
            admin.Id, new EditarUsuarioDto("Administrador Renombrado", administrador, null, false, null), CancellationToken.None));
        Assert.Equal("Administrador Renombrado", renombrado.NombreCompleto);
    }
}
