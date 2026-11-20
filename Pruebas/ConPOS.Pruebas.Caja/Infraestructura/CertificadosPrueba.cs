using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ConPOS.Comun.Fiscal.Firma;

namespace ConPOS.Pruebas.Infraestructura;

/// <summary>
/// Certificado autofirmado en memoria que reemplaza al almacén de Windows en las pruebas. Nunca se usan
/// los certificados reales de documentacion/certificados.
/// </summary>
public sealed class CertificadosPrueba : IProveedorCertificados
{
    private readonly byte[] _pfx;

    public CertificadosPrueba(string nombre = "ConPOS Pruebas")
    {
        using var rsa = RSA.Create(2048);
        var solicitud = new CertificateRequest($"CN={nombre}, O=Ferreteria de Pruebas", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificado = solicitud.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        _pfx = certificado.Export(X509ContentType.Pfx);
        Huella = certificado.Thumbprint;
        Nombre = nombre;
    }

    public string Huella { get; }

    public string Nombre { get; }

    /// <summary>Simula que el certificado no está instalado.</summary>
    public bool Instalado { get; set; } = true;

    public IReadOnlyList<CertificadoInfo> Listar() =>
        Instalado ? [new CertificadoInfo(Huella, Nombre, Nombre, DateTimeOffset.UtcNow.AddYears(1), true, "Usuario")] : [];

    public X509Certificate2? Buscar(string huella) =>
        Instalado && string.Equals(huella, Huella, StringComparison.OrdinalIgnoreCase)
            ? X509CertificateLoader.LoadPkcs12(_pfx, null, X509KeyStorageFlags.EphemeralKeySet)
            : null;
}
