using System.Security.Cryptography;

namespace ConPOS.Comun.Dominio.Seguridad;

/// <summary>
/// Hash de contraseñas y PIN con PBKDF2-SHA256. Lo usan el servidor y la caja (login sin conexión),
/// por eso vive en el dominio común. Formato: pbkdf2-sha256$iteraciones$sal$hash (Base64).
/// </summary>
public static class HasherContrasena
{
    private const string Prefijo = "pbkdf2-sha256";
    private const int Iteraciones = 100_000;
    private const int LongitudSal = 16;
    private const int LongitudHash = 32;

    public static string Hash(string contrasena)
    {
        ArgumentException.ThrowIfNullOrEmpty(contrasena);

        var sal = RandomNumberGenerator.GetBytes(LongitudSal);
        var hash = Rfc2898DeriveBytes.Pbkdf2(contrasena, sal, Iteraciones, HashAlgorithmName.SHA256, LongitudHash);
        return $"{Prefijo}${Iteraciones}${Convert.ToBase64String(sal)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verificar(string? contrasena, string? hashGuardado)
    {
        if (string.IsNullOrEmpty(contrasena) || string.IsNullOrEmpty(hashGuardado))
        {
            return false;
        }

        var partes = hashGuardado.Split('$');
        if (partes.Length != 4 || partes[0] != Prefijo || !int.TryParse(partes[1], out var iteraciones) || iteraciones < 1)
        {
            return false;
        }

        try
        {
            var sal = Convert.FromBase64String(partes[2]);
            var esperado = Convert.FromBase64String(partes[3]);
            var calculado = Rfc2898DeriveBytes.Pbkdf2(contrasena, sal, iteraciones, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
