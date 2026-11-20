using System.Security.Cryptography;
using System.Text;

namespace ConPOS.Caja.Infraestructura.Seguridad;

/// <summary>Cifrado con DPAPI de Windows, ligado a este equipo: si se copia la base a otra PC, el secreto no sirve.</summary>
public interface IProtectorDatos
{
    byte[] Proteger(string texto);
    string Desproteger(byte[] protegido);
}

internal sealed class ProtectorDatosDpapi : IProtectorDatos
{
    private const string SoloWindows = "La caja ConPOS solo funciona en Windows.";
    private static readonly byte[] Entropia = Encoding.UTF8.GetBytes("ConPOS.Caja.v1");

    public byte[] Proteger(string texto)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(SoloWindows);
        }

        return ProtectedData.Protect(Encoding.UTF8.GetBytes(texto), Entropia, DataProtectionScope.LocalMachine);
    }

    public string Desproteger(byte[] protegido)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(SoloWindows);
        }

        return Encoding.UTF8.GetString(ProtectedData.Unprotect(protegido, Entropia, DataProtectionScope.LocalMachine));
    }
}
