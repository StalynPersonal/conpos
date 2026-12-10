using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class UsuarioService(
    IUsuarioRepository usuarios,
    IRolRepository roles,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuarioActual,
    IValidator<CrearUsuarioDto> validador,
    IValidator<EditarUsuarioDto> validadorEdicion,
    IValidator<GuardarRolDto> validadorRol) : IUsuarioService
{
    public async Task<IReadOnlyList<UsuarioDto>> ListarAsync(CancellationToken cancellationToken)
    {
        var listaRoles = (await roles.ListarAsync(cancellationToken)).ToDictionary(r => r.Id, r => r.Nombre);
        var lista = await usuarios.ListarAsync(cancellationToken);
        return lista.Select(u => Mapear(u, listaRoles.GetValueOrDefault(u.RolId, "—"))).ToList();
    }

    public async Task<IReadOnlyList<RolDto>> ListarRolesAsync(CancellationToken cancellationToken)
    {
        var lista = await roles.ListarAsync(cancellationToken);
        var porRol = (await usuarios.ListarAsync(cancellationToken)).GroupBy(u => u.RolId).ToDictionary(g => g.Key, g => g.Count());
        return lista.Select(r => MapearRol(r, porRol.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<RolDto> CrearRolAsync(GuardarRolDto dto, CancellationToken cancellationToken)
    {
        await validadorRol.ValidateAndThrowAsync(dto, cancellationToken);
        await RechazarNombreRepetidoAsync(dto.Nombre, null, cancellationToken);

        var rol = new Rol(dto.Nombre, dto.Descripcion, dto.Permisos);
        roles.Agregar(rol);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return MapearRol(rol, 0);
    }

    public async Task<RolDto> EditarRolAsync(Guid rolId, GuardarRolDto dto, CancellationToken cancellationToken)
    {
        await validadorRol.ValidateAndThrowAsync(dto, cancellationToken);
        var rol = await roles.ObtenerPorIdAsync(rolId, cancellationToken) ?? throw new DominioException("El rol no existe.");
        await RechazarNombreRepetidoAsync(dto.Nombre, rol.Id, cancellationToken);

        // Si el Administrador pierde "Gestionar roles y permisos", nadie podría volver a arreglar los roles.
        // Durante la transición se exige tanto el permiso heredado como el nuevo granular (ADR 0020).
        if (rol.Nombre == Rol.Administrador
            && (!dto.Permisos.Contains(Permisos.AdminUsuarios) || !dto.Permisos.Contains(Permisos.PermisosGestionar)))
        {
            throw new DominioException("El rol Administrador no puede perder el permiso \"Usuarios y permisos\": nadie podría volver a editar los roles.");
        }

        var delRol = (await usuarios.ListarAsync(cancellationToken)).Where(u => u.RolId == rol.Id).ToList();
        var conPin = delRol.Where(u => u.HashPin is not null).ToList();
        if (rol.TienePermiso(Permisos.Autorizar) && !dto.Permisos.Contains(Permisos.Autorizar) && conPin.Count > 0)
        {
            throw new DominioException(
                $"Hay {conPin.Count} usuario(s) con PIN en este rol ({string.Join(", ", conPin.Select(u => u.NombreUsuario))}): " +
                "quíteles el PIN antes de quitar \"Autorizar operaciones con PIN de supervisor\".");
        }

        rol.Actualizar(dto.Nombre, dto.Descripcion);
        rol.AsignarPermisos(dto.Permisos);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return MapearRol(rol, delRol.Count);
    }

    public async Task EliminarRolAsync(Guid rolId, CancellationToken cancellationToken)
    {
        var rol = await roles.ObtenerPorIdAsync(rolId, cancellationToken) ?? throw new DominioException("El rol no existe.");
        if (rol.EsSistema)
        {
            throw new DominioException($"El rol {rol.Nombre} es del sistema: no se puede borrar.");
        }

        var cuantos = (await usuarios.ListarAsync(cancellationToken)).Count(u => u.RolId == rol.Id);
        if (cuantos > 0)
        {
            throw new DominioException($"No se puede borrar: {cuantos} usuario(s) tienen este rol. Cámbieles el rol primero.");
        }

        rol.MarcarEliminado();   // lógico: las cajas se enteran al sincronizar
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    private async Task RechazarNombreRepetidoAsync(string nombre, Guid? excepto, CancellationToken cancellationToken)
    {
        var buscado = nombre.Trim();
        if ((await roles.ListarAsync(cancellationToken)).Any(r => r.Id != excepto && string.Equals(r.Nombre, buscado, StringComparison.CurrentCultureIgnoreCase)))
        {
            throw new DominioException($"Ya existe el rol '{buscado}'.");
        }
    }

    private static RolDto MapearRol(Rol r, int usuariosDelRol) =>
        new(r.Id, r.Nombre, r.Descripcion, r.Permisos.ToList(), r.EsSistema, usuariosDelRol);

    public async Task<UsuarioDto> CrearAsync(CrearUsuarioDto dto, CancellationToken cancellationToken)
    {
        await validador.ValidateAndThrowAsync(dto, cancellationToken);

        var nombreUsuario = Usuario.NormalizarNombreUsuario(dto.NombreUsuario);
        if (await usuarios.ObtenerPorNombreUsuarioAsync(nombreUsuario, cancellationToken) is not null)
        {
            throw new DominioException($"Ya existe el usuario '{nombreUsuario}'.");
        }

        var rol = await roles.ObtenerPorIdAsync(dto.RolId, cancellationToken)
            ?? throw new DominioException("El rol seleccionado no existe.");
        ValidarPin(rol, !string.IsNullOrEmpty(dto.Pin));

        var usuario = new Usuario(nombreUsuario, dto.NombreCompleto, HasherContrasena.Hash(dto.Contrasena), rol.Id);
        usuario.AsignarDescuentoMaximo(dto.DescuentoMaximo);
        if (!string.IsNullOrEmpty(dto.Pin))
        {
            usuario.EstablecerPin(HasherContrasena.Hash(dto.Pin));
        }

        usuarios.Agregar(usuario);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(usuario, rol.Nombre);
    }

    public async Task<UsuarioDto> EditarAsync(Guid usuarioId, EditarUsuarioDto dto, CancellationToken cancellationToken)
    {
        await validadorEdicion.ValidateAndThrowAsync(dto, cancellationToken);
        var usuario = await usuarios.ObtenerPorIdAsync(usuarioId, cancellationToken) ?? throw new DominioException("El usuario no existe.");
        var rol = await roles.ObtenerPorIdAsync(dto.RolId, cancellationToken) ?? throw new DominioException("El rol seleccionado no existe.");

        if (rol.Id != usuario.RolId)
        {
            // Cambiar el rol propio podría dejar al usuario sin acceso al panel; quitar el último administrador, a todos.
            if (EsElActual(usuario, (await usuarioActual.ObtenerAsync(cancellationToken)).Usuario))
            {
                throw new DominioException("No puede cambiar su propio rol: pídaselo a otro administrador.");
            }

            var administrador = (await roles.ListarAsync(cancellationToken)).FirstOrDefault(r => r.Nombre == Rol.Administrador)?.Id;
            if (usuario.RolId == administrador && usuario.Activo
                && !(await usuarios.ListarAsync(cancellationToken)).Any(u => u.Id != usuario.Id && u.Activo && u.RolId == administrador))
            {
                throw new DominioException("Es el único administrador activo: no se le puede cambiar el rol.");
            }
        }

        var tendraPin = !dto.QuitarPin && (!string.IsNullOrEmpty(dto.NuevoPin) || usuario.HashPin is not null);
        ValidarPin(rol, tendraPin);

        usuario.Actualizar(dto.NombreCompleto);
        usuario.AsignarRol(rol.Id);
        usuario.AsignarDescuentoMaximo(dto.DescuentoMaximo);   // vacío = el general de la empresa
        if (dto.QuitarPin)
        {
            usuario.EstablecerPin(null);
        }
        else if (!string.IsNullOrEmpty(dto.NuevoPin))
        {
            usuario.EstablecerPin(HasherContrasena.Hash(dto.NuevoPin));
        }

        if (!string.IsNullOrEmpty(dto.NuevaContrasena))
        {
            usuario.CambiarContrasena(HasherContrasena.Hash(dto.NuevaContrasena));
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(usuario, rol.Nombre);
    }

    /// <summary>El PIN de supervisor solo sirve en un rol con permiso de autorizar; en otro, nunca se aceptaría.</summary>
    private static void ValidarPin(Rol rol, bool tienePin)
    {
        if (tienePin && !rol.TienePermiso(Permisos.Autorizar))
        {
            throw new DominioException(
                $"El rol {rol.Nombre} no autoriza operaciones: el PIN de supervisor no se usaría. Quite el PIN o elija un rol con permiso de autorizar (por ejemplo, Supervisor).");
        }
    }

    private static bool EsElActual(Usuario usuario, string? actual) =>
        string.Equals(actual, usuario.NombreUsuario, StringComparison.OrdinalIgnoreCase);

    public async Task CambiarEstadoAsync(Guid usuarioId, bool activo, CancellationToken cancellationToken)
    {
        var usuario = await usuarios.ObtenerPorIdAsync(usuarioId, cancellationToken)
            ?? throw new DominioException("El usuario no existe.");

        if (activo)
        {
            usuario.Activar();
        }
        else
        {
            // Nadie se queda fuera del panel por un clic: ni el usuario con la sesión abierta ni el último administrador.
            if (string.Equals((await usuarioActual.ObtenerAsync(cancellationToken)).Usuario, usuario.NombreUsuario, StringComparison.OrdinalIgnoreCase))
            {
                throw new DominioException("No puede desactivar su propio usuario.");
            }

            var administrador = (await roles.ListarAsync(cancellationToken)).FirstOrDefault(r => r.Nombre == Rol.Administrador)?.Id;
            if (usuario.RolId == administrador
                && !(await usuarios.ListarAsync(cancellationToken)).Any(u => u.Id != usuario.Id && u.Activo && u.RolId == administrador))
            {
                throw new DominioException("Es el único administrador activo: active otro administrador antes de desactivarlo.");
            }

            usuario.Desactivar();
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    private static UsuarioDto Mapear(Usuario u, string rol) =>
        new(u.Id, u.NombreUsuario, u.NombreCompleto, u.RolId, rol, u.Activo, u.HashPin is not null, u.CreadoEn, u.DescuentoMaximo);
}
