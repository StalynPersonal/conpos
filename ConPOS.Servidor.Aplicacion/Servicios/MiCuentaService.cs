using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>Autoservicio del usuario con la sesión abierta: sus datos y su contraseña (no su usuario ni su rol).</summary>
public sealed class MiCuentaService(
    IUsuarioRepository usuarios,
    IRolRepository roles,
    IUnidadDeTrabajo unidadDeTrabajo,
    IUsuarioActual usuarioActual,
    IValidator<CambiarMisDatosDto> validadorDatos,
    IValidator<CambiarMiContrasenaDto> validadorContrasena) : IMiCuentaService
{
    public async Task<MiCuentaDto> ObtenerAsync(CancellationToken cancellationToken)
    {
        var usuario = await ActualAsync(cancellationToken);
        return await MapearAsync(usuario, cancellationToken);
    }

    public async Task<MiCuentaDto> CambiarDatosAsync(CambiarMisDatosDto dto, CancellationToken cancellationToken)
    {
        await validadorDatos.ValidateAndThrowAsync(dto, cancellationToken);
        var usuario = await ActualAsync(cancellationToken);

        usuario.Actualizar(dto.NombreCompleto);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return await MapearAsync(usuario, cancellationToken);
    }

    public async Task CambiarContrasenaAsync(CambiarMiContrasenaDto dto, CancellationToken cancellationToken)
    {
        await validadorContrasena.ValidateAndThrowAsync(dto, cancellationToken);
        var usuario = await ActualAsync(cancellationToken);

        if (!HasherContrasena.Verificar(dto.ContrasenaActual, usuario.HashContrasena))
        {
            throw new DominioException("La contraseña actual no es correcta.");
        }

        usuario.CambiarContrasena(HasherContrasena.Hash(dto.ContrasenaNueva));
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    private async Task<Usuario> ActualAsync(CancellationToken cancellationToken)
    {
        var nombre = (await usuarioActual.ObtenerAsync(cancellationToken)).Usuario;
        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new DominioException("No hay un usuario con la sesión abierta.");
        }

        return await usuarios.ObtenerPorNombreUsuarioAsync(Usuario.NormalizarNombreUsuario(nombre), cancellationToken)
            ?? throw new DominioException("El usuario no existe.");
    }

    private async Task<MiCuentaDto> MapearAsync(Usuario usuario, CancellationToken cancellationToken)
    {
        var rol = await roles.ObtenerPorIdAsync(usuario.RolId, cancellationToken);
        return new MiCuentaDto(usuario.NombreUsuario, usuario.NombreCompleto, rol?.Nombre ?? "—");
    }
}
