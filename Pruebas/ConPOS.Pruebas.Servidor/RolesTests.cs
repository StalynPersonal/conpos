using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Pestaña Roles: crear, editar y borrar roles sin que nadie se quede fuera.</summary>
public sealed class RolesTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<T> Usuarios<T>(Func<IUsuarioService, Task<T>> accion) => servidor.EjecutarAsync<IUsuarioService, T>(accion);

    private async Task<RolDto> RolAsync(string nombre) => (await Usuarios(s => s.ListarRolesAsync(CancellationToken.None))).Single(r => r.Nombre == nombre);

    [Fact]
    public async Task Se_crea_edita_y_borra_un_rol_y_el_nombre_borrado_se_puede_reusar()
    {
        var creado = await Usuarios(s => s.CrearRolAsync(new GuardarRolDto("Encargado de tienda", "Supervisa la tienda",
            [Permisos.Vender, Permisos.ProductosVer, Permisos.InventarioVer]), CancellationToken.None));
        Assert.Equal((false, 0, 3), (creado.EsSistema, creado.Usuarios, creado.Permisos.Count));

        // Repetido (sin importar mayúsculas) y sin permisos: rechazados.
        await Assert.ThrowsAsync<DominioException>(() => Usuarios(s => s.CrearRolAsync(new GuardarRolDto("encargado DE tienda", null, [Permisos.Vender]), CancellationToken.None)));
        await Assert.ThrowsAsync<ValidationException>(() => Usuarios(s => s.CrearRolAsync(new GuardarRolDto("Vacío", null, []), CancellationToken.None)));

        var editado = await Usuarios(s => s.EditarRolAsync(creado.Id, new GuardarRolDto("Encargado", "Tienda", [Permisos.Vender, Permisos.ReportesVer]), CancellationToken.None));
        Assert.Equal(("Encargado", "Tienda"), (editado.Nombre, editado.Descripcion));
        Assert.Equal([Permisos.Vender, Permisos.ReportesVer], editado.Permisos);

        // Con un usuario no se borra; sin usuarios, sí. Después el nombre queda libre.
        var cajero = (await RolAsync(Rol.Cajero)).Id;
        var usuario = await Usuarios(s => s.CrearAsync(new CrearUsuarioDto("enc.roles", "Encargado Uno", "Clave123", creado.Id, null), CancellationToken.None));
        var conUsuario = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IUsuarioService>(s => s.EliminarRolAsync(creado.Id, CancellationToken.None)));
        Assert.Contains("1 usuario(s)", conUsuario.Message);
        await Usuarios(s => s.EditarAsync(usuario.Id, new EditarUsuarioDto("Encargado Uno", cajero, null, false, null), CancellationToken.None));
        await servidor.EjecutarAsync<IUsuarioService>(s => s.EliminarRolAsync(creado.Id, CancellationToken.None));
        Assert.DoesNotContain(await Usuarios(s => s.ListarRolesAsync(CancellationToken.None)), r => r.Id == creado.Id);
        await Usuarios(s => s.CrearRolAsync(new GuardarRolDto("Encargado", null, [Permisos.Vender]), CancellationToken.None));
    }

    [Fact]
    public async Task Los_roles_del_sistema_no_se_borran_ni_renombran_y_el_administrador_conserva_usuarios_y_permisos()
    {
        var admin = await RolAsync(Rol.Administrador);
        var error = await Assert.ThrowsAsync<DominioException>(() => Usuarios(s => s.EditarRolAsync(admin.Id,
            new GuardarRolDto(Rol.Administrador, admin.Descripcion, admin.Permisos.Where(p => p != Permisos.PermisosGestionar).ToList()), CancellationToken.None)));
        Assert.Contains("Usuarios y permisos", error.Message);

        var almacen = await RolAsync(Rol.Almacen);
        await Assert.ThrowsAsync<DominioException>(() => Usuarios(s => s.EditarRolAsync(almacen.Id, new GuardarRolDto("Bodega", null, almacen.Permisos), CancellationToken.None)));
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IUsuarioService>(s => s.EliminarRolAsync(almacen.Id, CancellationToken.None)));

        // Editar permisos de un rol del sistema sí se puede (y se puede volver atrás).
        var conCompras = await Usuarios(s => s.EditarRolAsync(almacen.Id, new GuardarRolDto(Rol.Almacen, "Bodega", [.. almacen.Permisos, Permisos.ComprasOrdenesVer]), CancellationToken.None));
        Assert.Contains(Permisos.ComprasOrdenesVer, conCompras.Permisos);
        await Usuarios(s => s.EditarRolAsync(almacen.Id, new GuardarRolDto(Rol.Almacen, almacen.Descripcion, almacen.Permisos), CancellationToken.None));
    }

    [Fact]
    public async Task No_se_quita_autorizar_de_un_rol_con_usuarios_con_pin_y_el_tope_de_descuento_se_guarda()
    {
        var rol = await Usuarios(s => s.CrearRolAsync(new GuardarRolDto("Supervisor nocturno", null, [Permisos.Vender, Permisos.Autorizar]), CancellationToken.None));
        var conPin = await Usuarios(s => s.CrearAsync(new CrearUsuarioDto("noche1", "Pedro Noche", "Clave123", rol.Id, "2468", DescuentoMaximo: 10m), CancellationToken.None));
        Assert.Equal(10m, conPin.DescuentoMaximo);

        var error = await Assert.ThrowsAsync<DominioException>(() => Usuarios(s => s.EditarRolAsync(rol.Id, new GuardarRolDto("Supervisor nocturno", null, [Permisos.Vender]), CancellationToken.None)));
        Assert.Contains("noche1", error.Message);

        // El tope se cambia al editar; vacío vuelve al general. Más de 100 no pasa.
        var sinTope = await Usuarios(s => s.EditarAsync(conPin.Id, new EditarUsuarioDto("Pedro Noche", rol.Id, null, false, null, DescuentoMaximo: null), CancellationToken.None));
        Assert.Null(sinTope.DescuentoMaximo);
        await Assert.ThrowsAsync<ValidationException>(() => Usuarios(s => s.EditarAsync(conPin.Id, new EditarUsuarioDto("Pedro Noche", rol.Id, null, false, null, 150m), CancellationToken.None)));

        // Quitándole el PIN, ya se puede quitar "Autorizar".
        await Usuarios(s => s.EditarAsync(conPin.Id, new EditarUsuarioDto("Pedro Noche", rol.Id, null, true, null), CancellationToken.None));
        var sinAutorizar = await Usuarios(s => s.EditarRolAsync(rol.Id, new GuardarRolDto("Supervisor nocturno", null, [Permisos.Vender]), CancellationToken.None));
        Assert.DoesNotContain(Permisos.Autorizar, sinAutorizar.Permisos);
    }
}
