using System.Security.Cryptography;
using System.Text.Json;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Licencias;

/// <summary>
/// Archivo de licencia firmado con ECDSA P-256. El proveedor firma con su clave privada
/// (herramienta ConPOS.Herramientas.Licencias); el servidor solo tiene la clave pública,
/// así que puede validar sin internet pero no puede fabricar licencias.
/// </summary>
public static class ArchivoLicencia
{
    private const string Formato = "conpos-licencia-v1";

    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private sealed record Envoltorio(string Formato, string Datos, string Firma);

    public static string Firmar(DatosLicencia datos, string clavePrivadaPem)
    {
        if (datos.Cajas < 1)
        {
            throw new DominioException("La licencia debe permitir al menos una caja.");
        }

        var bytesDatos = JsonSerializer.SerializeToUtf8Bytes(datos, OpcionesJson);
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(clavePrivadaPem);
        var firma = ecdsa.SignData(bytesDatos, HashAlgorithmName.SHA256);

        return JsonSerializer.Serialize(
            new Envoltorio(Formato, Convert.ToBase64String(bytesDatos), Convert.ToBase64String(firma)),
            OpcionesJson);
    }

    public static DatosLicencia Verificar(string contenido, string clavePublicaPem)
    {
        try
        {
            var envoltorio = JsonSerializer.Deserialize<Envoltorio>(contenido, OpcionesJson);
            if (envoltorio is null || envoltorio.Formato != Formato)
            {
                throw new DominioException("El archivo no es una licencia de ConPOS.");
            }

            var bytesDatos = Convert.FromBase64String(envoltorio.Datos);
            var firma = Convert.FromBase64String(envoltorio.Firma);

            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(clavePublicaPem);
            if (!ecdsa.VerifyData(bytesDatos, firma, HashAlgorithmName.SHA256))
            {
                throw new DominioException("La firma de la licencia no es válida.");
            }

            return JsonSerializer.Deserialize<DatosLicencia>(bytesDatos, OpcionesJson)
                ?? throw new DominioException("La licencia está vacía.");
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException)
        {
            throw new DominioException("El archivo de licencia está dañado o no es válido.");
        }
    }

    /// <summary>Crea un par de claves nuevo (lo usa la herramienta del proveedor).</summary>
    public static (string ClavePrivadaPem, string ClavePublicaPem) GenerarClaves()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (ecdsa.ExportPkcs8PrivateKeyPem(), ecdsa.ExportSubjectPublicKeyInfoPem());
    }
}
