using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace ConPOS.Servidor.WebApi.Seguridad;

/// <summary>
/// Clave con la que el servidor firma los tokens de las cajas. Se toma de "Seguridad:ClaveJwt" (Base64)
/// o, si no está configurada, se genera una vez y se guarda en C:\ProgramData\ConPOS\Servidor\clave-jwt.key.
/// </summary>
public sealed class ClaveFirmaJwt
{
    public ClaveFirmaJwt(IConfiguration configuracion)
    {
        var configurada = configuracion["Seguridad:ClaveJwt"];
        var bytes = string.IsNullOrWhiteSpace(configurada) ? LeerOCrearArchivo() : Convert.FromBase64String(configurada);
        Clave = new SymmetricSecurityKey(bytes);
    }

    public SymmetricSecurityKey Clave { get; }

    private static byte[] LeerOCrearArchivo()
    {
        var ruta = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ConPOS", "Servidor", "clave-jwt.key");

        if (File.Exists(ruta))
        {
            return File.ReadAllBytes(ruta);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        var nueva = RandomNumberGenerator.GetBytes(64);
        File.WriteAllBytes(ruta, nueva);
        return nueva;
    }
}
