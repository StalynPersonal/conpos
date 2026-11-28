using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Seguridad;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>Inicio de sesión contra la copia local de usuarios: funciona sin conexión con el servidor.</summary>
public sealed class AutenticacionLocalService(
    IAlmacenLocal almacenLocal,
    ISesionCaja sesion,
    IVentaEnCurso ventaEnCurso,
    TimeProvider reloj) : IAutenticacionLocalService
{
    private const string Incorrecto = "Usuario o contraseña incorrectos.";

    public async Task<ResultadoOperacion> IniciarSesionAsync(string nombreUsuario, string contrasena, CancellationToken cancellationToken)
    {
        var normalizado = (nombreUsuario ?? string.Empty).Trim().ToLowerInvariant();
        var usuario = string.IsNullOrEmpty(normalizado) ? null : await almacenLocal.ObtenerUsuarioAsync(normalizado, cancellationToken);

        if (usuario is null || !HasherContrasena.Verificar(contrasena, usuario.HashContrasena))
        {
            await almacenLocal.RegistrarAuditoriaAsync("InicioSesionFallido", "Usuario", usuario?.Id, normalizado, null, cancellationToken);
            return ResultadoOperacion.Falla(Incorrecto);
        }

        if (!usuario.Activo)
        {
            await almacenLocal.RegistrarAuditoriaAsync("InicioSesionFallido", "Usuario", usuario.Id, "Usuario desactivado", usuario.NombreUsuario, cancellationToken);
            return ResultadoOperacion.Falla("El usuario está desactivado.");
        }

        sesion.Iniciar(new SesionUsuario(
            usuario.Id, usuario.NombreUsuario, usuario.NombreCompleto, usuario.Rol,
            usuario.Permisos.ToHashSet(), reloj.GetUtcNow(), usuario.DescuentoMaximo));

        await almacenLocal.RegistrarAuditoriaAsync("InicioSesion", "Usuario", usuario.Id, null, usuario.NombreUsuario, cancellationToken);
        return ResultadoOperacion.Ok();
    }

    public async Task CerrarSesionAsync(CancellationToken cancellationToken)
    {
        if (sesion.Actual is { } actual)
        {
            await almacenLocal.RegistrarAuditoriaAsync("CierreSesion", "Usuario", actual.UsuarioId, null, actual.NombreUsuario, cancellationToken);
        }

        // Una venta a medio armar no pasa al siguiente usuario.
        ventaEnCurso.Limpiar();
        sesion.Cerrar();
    }
}
