using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Seguridad;

public sealed class Usuario : EntidadSincronizable
{
    private Usuario() { }

    private Usuario(Guid id) : base(id) { }

    public Usuario(string nombreUsuario, string nombreCompleto, string hashContrasena, Guid rolId)
    {
        NombreUsuario = NormalizarNombreUsuario(nombreUsuario);
        NombreCompleto = Guardia.Texto(nombreCompleto, "El nombre completo", 150);
        HashContrasena = Guardia.Texto(hashContrasena, "La contraseña", 300);
        RolId = Guardia.Id(rolId, "El rol");
        Activo = true;
    }

    public string NombreUsuario { get; private set; } = string.Empty;
    public string NombreCompleto { get; private set; } = string.Empty;
    public string HashContrasena { get; private set; } = string.Empty;
    public string? HashPin { get; private set; }
    public Guid RolId { get; private set; }
    public bool Activo { get; private set; }

    public void CambiarContrasena(string hashContrasena) =>
        HashContrasena = Guardia.Texto(hashContrasena, "La contraseña", 300);

    public void EstablecerPin(string? hashPin) => HashPin = hashPin;

    public void AsignarRol(Guid rolId) => RolId = Guardia.Id(rolId, "El rol");

    public void Actualizar(string nombreCompleto) =>
        NombreCompleto = Guardia.Texto(nombreCompleto, "El nombre completo", 150);

    public void Activar() => Activo = true;
    public void Desactivar() => Activo = false;

    public static string NormalizarNombreUsuario(string? nombreUsuario)
    {
        var limpio = Guardia.Texto(nombreUsuario, "El usuario", 50).ToLowerInvariant();
        return limpio.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
            ? limpio
            : throw new DominioException("El usuario solo puede tener letras, números, punto, guion o guion bajo.");
    }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static Usuario Replicar(
        Guid id, string nombreUsuario, string nombreCompleto, string hashContrasena, string? hashPin,
        Guid rolId, bool activo, long version, bool eliminado)
    {
        var usuario = new Usuario(id)
        {
            NombreUsuario = nombreUsuario,
            NombreCompleto = nombreCompleto,
            HashContrasena = hashContrasena,
            HashPin = hashPin,
            RolId = rolId,
            Activo = activo,
        };
        usuario.EstablecerVersionReplicada(version, eliminado);
        return usuario;
    }
}
