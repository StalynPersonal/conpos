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

    /// <summary>
    /// Tope de descuento de este usuario, en %. Sin PIN puede dar hasta este tope; al autorizar con su PIN, aprueba hasta este
    /// tope. Vacío (en pantalla, 0): sin tope propio: sin PIN usa el general de la empresa y, al autorizar, no tiene límite.
    /// </summary>
    public decimal? DescuentoMaximo { get; private set; }

    /// <summary>0 o vacío = sin tope propio (se guarda vacío).</summary>
    public void AsignarDescuentoMaximo(decimal? porcentaje) =>
        DescuentoMaximo = porcentaje switch
        {
            null or 0 => null,
            < 0 or > 100 => throw new DominioException("El descuento máximo debe estar entre 0 % y 100 %."),
            _ => Math.Round(porcentaje.Value, 2, MidpointRounding.AwayFromZero),
        };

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
        Guid rolId, bool activo, long version, bool eliminado, decimal? descuentoMaximo = null)
    {
        var usuario = new Usuario(id)
        {
            NombreUsuario = nombreUsuario,
            NombreCompleto = nombreCompleto,
            HashContrasena = hashContrasena,
            HashPin = hashPin,
            RolId = rolId,
            Activo = activo,
            DescuentoMaximo = descuentoMaximo,
        };
        usuario.EstablecerVersionReplicada(version, eliminado);
        return usuario;
    }
}
