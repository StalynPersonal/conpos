using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ConPOS.Comun.Fiscal.Firma;

/// <summary>Certificado del almacén de Windows que puede firmar (tiene clave privada).</summary>
public sealed record CertificadoInfo(string Huella, string Sujeto, string Emisor, DateTimeOffset VenceEn, bool TieneClavePrivada, string Almacen);

/// <summary>Busca certificados de firma por su huella.</summary>
public interface IProveedorCertificados
{
    IReadOnlyList<CertificadoInfo> Listar();

    /// <summary>El certificado con su clave privada (puede ser no exportable), o null si no está.</summary>
    X509Certificate2? Buscar(string huella);
}

/// <summary>
/// Almacén personal de Windows del equipo (LocalMachine\My) y del usuario (CurrentUser\My). El certificado
/// se instala marcado como no exportable: ConPOS solo lo usa para firmar y nunca guarda la clave.
/// </summary>
public sealed class AlmacenCertificadosWindows : IProveedorCertificados
{
    private static readonly StoreLocation[] Ubicaciones = [StoreLocation.LocalMachine, StoreLocation.CurrentUser];

    public IReadOnlyList<CertificadoInfo> Listar()
    {
        var lista = new List<CertificadoInfo>();
        foreach (var ubicacion in Ubicaciones)
        {
            try
            {
                using var almacen = new X509Store(StoreName.My, ubicacion);
                almacen.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                foreach (var certificado in almacen.Certificates)
                {
                    using (certificado)
                    {
                        if (certificado.HasPrivateKey && certificado.NotAfter > DateTime.Now.AddYears(-2))
                        {
                            lista.Add(new CertificadoInfo(certificado.Thumbprint, certificado.GetNameInfo(X509NameType.SimpleName, false),
                                certificado.GetNameInfo(X509NameType.SimpleName, true), certificado.NotAfter, true,
                                ubicacion == StoreLocation.LocalMachine ? "Equipo" : "Usuario"));
                        }
                    }
                }
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // Sin permiso para abrir ese almacén: se usa el otro.
            }
        }

        return lista.DistinctBy(c => c.Huella).OrderBy(c => c.Sujeto).ToList();
    }

    public X509Certificate2? Buscar(string huella)
    {
        var normalizada = huella.Replace(" ", string.Empty);
        foreach (var ubicacion in Ubicaciones)
        {
            try
            {
                using var almacen = new X509Store(StoreName.My, ubicacion);
                almacen.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                // Puede haber más de una copia del mismo certificado (ej. una en Equipo y otra en Usuario). Se
                // devuelve la primera cuya clave privada SÍ se puede usar para firmar; las demás se descartan.
                foreach (var certificado in almacen.Certificates
                    .Find(X509FindType.FindByThumbprint, normalizada, validOnly: false).OfType<X509Certificate2>())
                {
                    if (certificado.HasPrivateKey && ClavePrivadaUsable(certificado))
                    {
                        return certificado;
                    }

                    certificado.Dispose();
                }
            }
            catch (CryptographicException)
            {
            }
        }

        return null;
    }

    /// <summary>
    /// La clave privada del certificado se puede usar para firmar. No basta con <see cref="X509Certificate2.HasPrivateKey"/>:
    /// una copia en el almacén del equipo puede tener la clave en un contenedor inaccesible para el usuario que corre la caja
    /// ("el conjunto de claves no existe" / "tipo de proveedor no válido"). Se comprueba firmando un dato de prueba.
    /// </summary>
    public static bool ClavePrivadaUsable(X509Certificate2 certificado)
    {
        try
        {
            using var clave = certificado.GetRSAPrivateKey();
            if (clave is null)
            {
                return false;
            }

            clave.SignData([1], HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
