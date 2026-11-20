using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class AutenticacionService(IUsuarioRepository usuarios, IRolRepository roles) : IAutenticacionService
{
    public async Task<UsuarioAutenticadoDto?> AutenticarAsync(string nombreUsuario, string contrasena, CancellationToken cancellationToken)
    {
        string normalizado;
        try
        {
            normalizado = Usuario.NormalizarNombreUsuario(nombreUsuario);
        }
        catch (DominioException)
        {
            return null;
        }

        var usuario = await usuarios.ObtenerPorNombreUsuarioAsync(normalizado, cancellationToken);
        if (usuario is not { Activo: true, Eliminado: false } || !HasherContrasena.Verificar(contrasena, usuario.HashContrasena))
        {
            return null;
        }

        var rol = await roles.ObtenerPorIdAsync(usuario.RolId, cancellationToken);
        return new UsuarioAutenticadoDto(
            usuario.Id,
            usuario.NombreUsuario,
            usuario.NombreCompleto,
            rol?.Nombre ?? string.Empty,
            rol?.Permisos.ToList() ?? []);
    }
}
