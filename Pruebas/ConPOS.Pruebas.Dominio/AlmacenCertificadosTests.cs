using System.Security.Cryptography.X509Certificates;
using ConPOS.Comun.Fiscal.Firma;

namespace ConPOS.Pruebas.Dominio;

/// <summary>La caja solo firma con un certificado cuya clave privada realmente se pueda usar (no basta HasPrivateKey).</summary>
public sealed class AlmacenCertificadosTests
{
    [Fact]
    public void Un_certificado_con_su_clave_privada_es_usable()
    {
        using var certificado = ComprobantesFiscalesTests.CertificadoPrueba();

        Assert.True(certificado.HasPrivateKey);
        Assert.True(AlmacenCertificadosWindows.ClavePrivadaUsable(certificado));
    }

    [Fact]
    public void Un_certificado_sin_clave_privada_no_es_usable()
    {
        using var conClave = ComprobantesFiscalesTests.CertificadoPrueba();
        // Solo la parte pública (como una copia cuyo contenedor de clave es inaccesible): no se puede firmar con ella.
        using var soloPublico = X509CertificateLoader.LoadCertificate(conClave.Export(X509ContentType.Cert));

        Assert.False(soloPublico.HasPrivateKey);
        Assert.False(AlmacenCertificadosWindows.ClavePrivadaUsable(soloPublico));
    }
}
