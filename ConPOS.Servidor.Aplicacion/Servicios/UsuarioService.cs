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
    IValidator<CrearUsuarioDto> validador) : IUsuarioService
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
        return lista.Select(r => new RolDto(r.Id, r.Nombre, r.Descripcion, r.Permisos.ToList(), r.EsSistema)).ToList();
    }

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

        var usuario = new Usuario(nombreUsuario, dto.NombreCompleto, HasherContrasena.Hash(dto.Contrasena), rol.Id);
        if (!string.IsNullOrEmpty(dto.Pin))
        {
            usuario.EstablecerPin(HasherContrasena.Hash(dto.Pin));
        }

        usuarios.Agregar(usuario);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(usuario, rol.Nombre);
    }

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
        new(u.Id, u.NombreUsuario, u.NombreCompleto, u.RolId, rol, u.Activo, u.HashPin is not null);
}
