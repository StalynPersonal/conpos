using System.Text.RegularExpressions;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Correo;

/// <summary>
/// Servidor de correo (SMTP) con el que el servidor de ConPOS envía las facturas en PDF (una sola fila). La contraseña se
/// guarda protegida: nunca en claro.
/// </summary>
public sealed partial class ConfiguracionCorreo : EntidadAuditable
{
    public ConfiguracionCorreo()
    {
        Puerto = 587;
        UsarSsl = true;
    }

    public string? Servidor { get; private set; }
    public int Puerto { get; private set; }
    public bool UsarSsl { get; private set; }
    public string? Usuario { get; private set; }
    public string? ContrasenaProtegida { get; private set; }
    public string? Remitente { get; private set; }
    public string? NombreRemitente { get; private set; }

    public bool EstaConfigurada => !string.IsNullOrWhiteSpace(Servidor) && !string.IsNullOrWhiteSpace(Remitente);

    /// <param name="contrasenaProtegida">Null deja la que había; vacío la borra.</param>
    public void Actualizar(string? servidor, int puerto, bool usarSsl, string? usuario, string? contrasenaProtegida, string? remitente, string? nombreRemitente)
    {
        if (puerto is < 1 or > 65535)
        {
            throw new DominioException("El puerto debe estar entre 1 y 65535.");
        }

        var correo = Guardia.TextoOpcional(remitente, "El correo del remitente", 150);
        if (correo is not null && !EsCorreoValido(correo))
        {
            throw new DominioException($"\"{correo}\" no es un correo válido.");
        }

        Servidor = Guardia.TextoOpcional(servidor, "El servidor de correo", 150);
        Puerto = puerto;
        UsarSsl = usarSsl;
        Usuario = Guardia.TextoOpcional(usuario, "El usuario", 150);
        if (contrasenaProtegida is not null)
        {
            ContrasenaProtegida = contrasenaProtegida.Length == 0 ? null : contrasenaProtegida;
        }

        Remitente = correo;
        NombreRemitente = Guardia.TextoOpcional(nombreRemitente, "El nombre del remitente", 100);
    }

    public static bool EsCorreoValido(string? correo) => correo is { Length: <= 150 } && PatronCorreo().IsMatch(correo.Trim());

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex PatronCorreo();
}
