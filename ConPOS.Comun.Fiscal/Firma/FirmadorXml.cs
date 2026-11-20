using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace ConPOS.Comun.Fiscal.Firma;

/// <summary>
/// Firma XMLDSig "envolvente" como la exige la DGII: C14N, RSA-SHA256, digest SHA-256, referencia al
/// documento completo (URI="") y el certificado en KeyInfo. La firma va al final del elemento raíz.
/// La clave privada puede ser no exportable (almacén de Windows): solo se usa para firmar.
/// </summary>
public static class FirmadorXml
{
    public const string MetodoFirma = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";
    public const string MetodoDigest = "http://www.w3.org/2001/04/xmlenc#sha256";

    /// <summary>Firma el XML y devuelve el documento firmado (sin reformatear) y el valor de la firma.</summary>
    public static (string Xml, string ValorFirma) Firmar(string xml, X509Certificate2 certificado)
    {
        var clave = certificado.GetRSAPrivateKey()
            ?? throw new CryptographicException("El certificado no tiene clave privada RSA disponible para firmar.");

        var documento = Cargar(xml);
        var firmado = new SignedXml(documento) { SigningKey = clave };
        firmado.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        firmado.SignedInfo.SignatureMethod = MetodoFirma;

        var referencia = new Reference(string.Empty) { DigestMethod = MetodoDigest };
        referencia.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        firmado.AddReference(referencia);

        var info = new KeyInfo();
        info.AddClause(new KeyInfoX509Data(certificado));
        firmado.KeyInfo = info;

        firmado.ComputeSignature();
        var firma = firmado.GetXml();
        documento.DocumentElement!.AppendChild(documento.ImportNode(firma, deep: true));

        var valor = Convert.ToBase64String(firmado.SignatureValue!);
        return (documento.OuterXml, valor);
    }

    /// <summary>Verifica la firma con el certificado incluido en el propio XML.</summary>
    public static bool Verificar(string xml, out X509Certificate2? certificado)
    {
        certificado = null;
        try
        {
            var documento = Cargar(xml);
            var nodo = documento.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl);
            if (nodo.Count != 1)
            {
                return false;
            }

            var firmado = new SignedXml(documento);
            firmado.LoadXml((XmlElement)nodo[0]!);
            certificado = firmado.KeyInfo?.OfType<KeyInfoX509Data>().SelectMany(d => d.Certificates?.OfType<X509Certificate2>() ?? []).FirstOrDefault();
            return certificado is not null && firmado.CheckSignature(certificado, verifySignatureOnly: true);
        }
        catch (Exception ex) when (ex is CryptographicException or XmlException)
        {
            return false;
        }
    }

    /// <summary>Valor de la firma (SignatureValue) de un XML ya firmado.</summary>
    public static string? LeerValorFirma(string xml)
    {
        var documento = Cargar(xml);
        return documento.GetElementsByTagName("SignatureValue", SignedXml.XmlDsigNamespaceUrl) is { Count: 1 } nodos
            ? nodos[0]!.InnerText.Trim()
            : null;
    }

    /// <summary>
    /// Código de seguridad de la representación impresa: los primeros 6 caracteres del valor de la firma
    /// del e-CF (verificar contra la norma vigente, ADR 0011).
    /// </summary>
    public static string CodigoSeguridad(string valorFirma) =>
        valorFirma.Length >= 6 ? valorFirma[..6] : throw new ArgumentException("La firma es demasiado corta.", nameof(valorFirma));

    private static XmlDocument Cargar(string xml)
    {
        var documento = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using var lector = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        documento.Load(lector);
        return documento;
    }
}
