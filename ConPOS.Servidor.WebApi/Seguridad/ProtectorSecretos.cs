using System.Security.Cryptography;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace ConPOS.Servidor.WebApi.Seguridad;

/// <summary>Protección de secretos con ASP.NET Core Data Protection (claves del equipo del servidor).</summary>
internal sealed class ProtectorSecretos(IDataProtectionProvider proveedor) : IProtectorSecretos
{
    private readonly IDataProtector _protector = proveedor.CreateProtector("ConPOS.Secretos.v1");

    public string Proteger(string texto) => _protector.Protect(texto);

    public string? Desproteger(string protegido)
    {
        try
        {
            return _protector.Unprotect(protegido);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
