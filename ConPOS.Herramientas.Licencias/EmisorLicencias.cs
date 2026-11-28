using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ConPOS.Comun.Dominio.Licencias;

namespace ConPOS.Herramientas.Licencias;

/// <summary>Una licencia emitida: el archivo y lo que dice.</summary>
public sealed record LicenciaEmitida(string Archivo, DatosLicencia Datos);

/// <summary>
/// Emisión de licencias del proveedor: firma con la clave privada, comprueba la firma con la clave pública que sale de
/// esa misma clave privada, guarda el archivo sin pisar otro y lo anota en el registro de licencias emitidas.
/// </summary>
public static class EmisorLicencias
{
    public const string NombreClavePrivada = "conpos-clave-privada.pem";
    public const string NombreClavePublica = "conpos-clave-publica.pem";
    public const string NombreRegistro = "licencias-emitidas.csv";
    public const string CarpetaLicencias = "licencias";

    /// <summary>Carpeta del proveedor: %PROGRAMDATA%\ConPOS\Proveedor (junto a Servidor y Caja).</summary>
    public static string CarpetaPredeterminada =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ConPOS", "Proveedor");

    /// <summary>Donde estaban las claves antes: %USERPROFILE%\ConPOS-Proveedor.</summary>
    public static string CarpetaAnterior =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ConPOS-Proveedor");

    /// <summary>
    /// Crea la carpeta del proveedor con permisos solo para el usuario actual y los administradores: ProgramData lo pueden
    /// leer todos los usuarios del equipo, y aquí está la clave privada.
    /// </summary>
    public static void PrepararCarpeta(string carpeta)
    {
        var existia = Directory.Exists(carpeta);
        Directory.CreateDirectory(carpeta);
        if (existia || !OperatingSystem.IsWindows())
        {
            return;
        }

        var seguridad = new System.Security.AccessControl.DirectorySecurity();
        seguridad.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var herencia = System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit;
        foreach (var identidad in new System.Security.Principal.IdentityReference[]
                 {
                     System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                     new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, null),
                 })
        {
            seguridad.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(identidad,
                System.Security.AccessControl.FileSystemRights.FullControl, herencia, System.Security.AccessControl.PropagationFlags.None,
                System.Security.AccessControl.AccessControlType.Allow));
        }

        new DirectoryInfo(carpeta).SetAccessControl(seguridad);
    }

    /// <summary>
    /// Si las claves siguen en la carpeta anterior y no en la nueva, las mueve (con las licencias y el registro).
    /// Devuelve lo que movió.
    /// </summary>
    public static IReadOnlyList<string> MoverDesde(string anterior, string nueva)
    {
        var privadaAnterior = Path.Combine(anterior, NombreClavePrivada);
        if (!File.Exists(privadaAnterior) || File.Exists(Path.Combine(nueva, NombreClavePrivada)))
        {
            return [];
        }

        PrepararCarpeta(nueva);
        var movidos = new List<string>();
        foreach (var archivo in Directory.GetFiles(anterior))
        {
            var destino = Path.Combine(nueva, Path.GetFileName(archivo));
            if (!File.Exists(destino))
            {
                Mover(archivo, destino);
                movidos.Add(destino);
            }
        }

        var licencias = Path.Combine(anterior, CarpetaLicencias);
        if (Directory.Exists(licencias))
        {
            Directory.CreateDirectory(Path.Combine(nueva, CarpetaLicencias));
            foreach (var archivo in Directory.GetFiles(licencias))
            {
                var destino = Path.Combine(nueva, CarpetaLicencias, Path.GetFileName(archivo));
                if (!File.Exists(destino))
                {
                    Mover(archivo, destino);
                    movidos.Add(destino);
                }
            }
        }

        return movidos;
    }

    /// <summary>Solo los dígitos de un RNC o cédula.</summary>
    public static string Digitos(string? texto) => new((texto ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    /// <summary>RNC (9 dígitos) o cédula (11 dígitos).</summary>
    public static bool EsRncValido(string? texto) => Digitos(texto).Length is 9 or 11;

    /// <summary>Crea el par de claves. No sobrescribe una clave privada que ya existe.</summary>
    public static (string Privada, string Publica) CrearClaves(string carpeta)
    {
        PrepararCarpeta(carpeta);
        var rutaPrivada = Path.Combine(carpeta, NombreClavePrivada);
        var rutaPublica = Path.Combine(carpeta, NombreClavePublica);
        if (File.Exists(rutaPrivada))
        {
            throw new InvalidOperationException($"Ya existe {rutaPrivada}. No se sobrescribe: perderla impide emitir licencias.");
        }

        var (privada, publica) = ArchivoLicencia.GenerarClaves();
        File.WriteAllText(rutaPrivada, privada);
        File.WriteAllText(rutaPublica, publica);
        return (rutaPrivada, rutaPublica);
    }

    /// <summary>
    /// Firma la licencia y la guarda en <paramref name="carpetaSalida"/> con un nombre que no pisa otro archivo
    /// (o en <paramref name="archivo"/> si se indica). La verifica antes de darla por buena y la anota en el registro.
    /// </summary>
    public static LicenciaEmitida Emitir(
        string clavePrivadaPem, string cliente, string rnc, int cajas, DateOnly hoy, DateOnly? vence, string carpetaSalida,
        string carpetaRegistro, string? archivo = null)
    {
        var datos = new DatosLicencia(Guid.CreateVersion7().ToString(), cliente.Trim(), Digitos(rnc), cajas, hoy, vence);
        var contenido = ArchivoLicencia.Firmar(datos, clavePrivadaPem);

        // Comprobación: la misma verificación que hace el servidor, con la clave pública de esta clave privada.
        var verificada = ArchivoLicencia.Verificar(contenido, ClavePublicaDe(clavePrivadaPem));
        if (verificada != datos)
        {
            throw new InvalidOperationException("La licencia generada no pasó la verificación.");
        }

        var ruta = archivo ?? RutaLibre(carpetaSalida, $"licencia-{Simplificar(cliente)}-{datos.Rnc}-{hoy:yyyyMMdd}");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ruta))!);
        File.WriteAllText(ruta, contenido);
        Anotar(carpetaRegistro, datos, ruta);
        return new LicenciaEmitida(ruta, datos);
    }

    /// <summary>La clave pública (PEM) que corresponde a la privada.</summary>
    public static string ClavePublicaDe(string clavePrivadaPem)
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(clavePrivadaPem);
        return ecdsa.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>
    /// Copia y borra en vez de File.Move: un archivo movido conserva los permisos de su carpeta anterior (donde todos los
    /// usuarios podían leerlo); el copiado toma los de la carpeta nueva, restringida.
    /// </summary>
    private static void Mover(string origen, string destino)
    {
        File.Copy(origen, destino);
        File.Delete(origen);
    }

    /// <summary>Agrega la licencia al registro (CSV separado por punto y coma, se abre con Excel).</summary>
    private static void Anotar(string carpeta, DatosLicencia datos, string archivo)
    {
        Directory.CreateDirectory(carpeta);
        var ruta = Path.Combine(carpeta, NombreRegistro);
        var linea = new StringBuilder();
        if (!File.Exists(ruta))
        {
            linea.AppendLine("Emitida;Cliente;RNC;Cajas;Vence;Id;Archivo");
        }

        linea.AppendLine(string.Join(';',
            datos.EmitidaEn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Csv(datos.Cliente), datos.Rnc,
            datos.Cajas.ToString(CultureInfo.InvariantCulture), datos.VenceEn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "sin vencimiento",
            datos.Id, Csv(Path.GetFullPath(archivo))));
        File.AppendAllText(ruta, linea.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string Csv(string valor) => valor.Contains(';') || valor.Contains('"') ? $"\"{valor.Replace("\"", "\"\"")}\"" : valor;

    private static string RutaLibre(string carpeta, string nombre)
    {
        var ruta = Path.Combine(carpeta, nombre + ".conpos");
        for (var i = 2; File.Exists(ruta); i++)
        {
            ruta = Path.Combine(carpeta, $"{nombre}-{i}.conpos");
        }

        return ruta;
    }

    /// <summary>"Ferretería El Martillo, SRL" → "ferreteria-el-martillo-srl".</summary>
    public static string Simplificar(string texto)
    {
        var sinTildes = new string(texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var guiones = new string(sinTildes.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        var partes = guiones.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var resultado = string.Join('-', partes);
        return resultado.Length == 0 ? "cliente" : resultado.Length > 40 ? resultado[..40].TrimEnd('-') : resultado;
    }
}
