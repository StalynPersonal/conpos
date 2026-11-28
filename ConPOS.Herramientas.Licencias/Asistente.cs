using System.Globalization;

namespace ConPOS.Herramientas.Licencias;

/// <summary>
/// Asistente para generar licencias sin escribir comandos: pregunta cada dato, lo valida, muestra un resumen, genera la
/// licencia, la comprueba y la anota en el registro. Se abre con doble clic en la herramienta (sin parámetros).
/// </summary>
public sealed class Asistente(TextReader entrada, TextWriter salida, string carpetaProveedor, DateOnly hoy, string? carpetaAnterior = null)
{
    public int Ejecutar()
    {
        salida.WriteLine("==============================================================");
        salida.WriteLine(" ConPOS · Generar licencia (uso exclusivo del Ingeniero Stalyn Contreras)");
        salida.WriteLine("==============================================================");
        salida.WriteLine();

        var clave = ClavePrivada();
        if (clave is null)
        {
            return 1;
        }

        do
        {
            if (!GenerarUna(clave))
            {
                salida.WriteLine("No se generó ninguna licencia.");
            }

            salida.WriteLine();
        }
        while (SiNo("¿Generar otra licencia? (S/N): "));

        return 0;
    }

    private bool GenerarUna(string clavePrivada)
    {
        var cliente = Preguntar("Nombre del cliente (razón social): ", t =>
            t.Length is >= 2 and <= 150 ? null : "Escriba el nombre del cliente (de 2 a 150 caracteres).");
        var rnc = Preguntar("RNC o cédula del cliente (el mismo de su empresa en ConPOS): ", t =>
            EmisorLicencias.EsRncValido(t) ? null : "El RNC tiene 9 dígitos y la cédula 11 (puede llevar guiones).");
        var cajas = int.Parse(Preguntar("Cantidad de cajas: ", t =>
            int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 999 ? null : "Escriba un número de 1 a 999."),
            CultureInfo.InvariantCulture);
        var textoVence = Preguntar("Vence (dd/mm/aaaa, o Enter para que no venza): ", t =>
            t.Length == 0 ? null
            : Fecha(t) is not { } fecha ? "Escriba la fecha como 31/12/2027, o deje vacío."
            : fecha <= hoy ? "La fecha de vencimiento debe ser posterior a hoy." : null, permitirVacio: true);
        var vence = textoVence.Length == 0 ? null : Fecha(textoVence);

        salida.WriteLine();
        salida.WriteLine("Resumen:");
        salida.WriteLine($"  Cliente ...... {cliente}");
        salida.WriteLine($"  RNC/cédula ... {EmisorLicencias.Digitos(rnc)}");
        salida.WriteLine($"  Cajas ........ {cajas}");
        salida.WriteLine($"  Vence ........ {(vence is { } v ? v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "sin vencimiento")}");
        salida.WriteLine();
        if (!SiNo("¿Generar la licencia con estos datos? (S/N): "))
        {
            return false;
        }

        var emitida = EmisorLicencias.Emitir(clavePrivada, cliente, rnc, cajas, hoy, vence,
            Path.Combine(carpetaProveedor, EmisorLicencias.CarpetaLicencias), carpetaProveedor);
        salida.WriteLine();
        salida.WriteLine("Licencia generada y comprobada:");
        salida.WriteLine($"  {emitida.Archivo}");
        salida.WriteLine($"Quedó anotada en {Path.Combine(carpetaProveedor, EmisorLicencias.NombreRegistro)}.");
        salida.WriteLine("Entréguela al cliente: se carga en el panel, en Configuración > Licencia.");
        return true;
    }

    /// <summary>La clave privada de la carpeta del proveedor; si no existe, ofrece crear el par de claves.</summary>
    private string? ClavePrivada()
    {
        if (carpetaAnterior is not null && EmisorLicencias.MoverDesde(carpetaAnterior, carpetaProveedor) is { Count: > 0 } movidos)
        {
            salida.WriteLine($"Las claves estaban en {carpetaAnterior}: se movieron a {carpetaProveedor} ({movidos.Count} archivo(s)).");
            salida.WriteLine();
        }

        var ruta = Path.Combine(carpetaProveedor, EmisorLicencias.NombreClavePrivada);
        if (File.Exists(ruta))
        {
            salida.WriteLine($"Clave del proveedor: {ruta}");
            salida.WriteLine();
            return File.ReadAllText(ruta);
        }

        salida.WriteLine($"No se encontró la clave privada del proveedor en {ruta}.");
        salida.WriteLine("Si ya tiene una (en otro equipo o en un respaldo), cópiela a esa carpeta y vuelva a abrir esta herramienta.");
        salida.WriteLine("Crear claves nuevas solo se hace una vez: los servidores de ConPOS no aceptan licencias de claves nuevas");
        salida.WriteLine("hasta que se les configure la clave pública nueva.");
        if (!SiNo("¿Crear claves nuevas ahora? (S/N): "))
        {
            return null;
        }

        var (privada, publica) = EmisorLicencias.CrearClaves(carpetaProveedor);
        salida.WriteLine($"Clave privada: {privada}  (GUÁRDELA y haga dos respaldos; nunca la comparta)");
        salida.WriteLine($"Clave pública: {publica}  (se configura en el servidor)");
        salida.WriteLine();
        return File.ReadAllText(privada);
    }

    private string Preguntar(string pregunta, Func<string, string?> validar, bool permitirVacio = false)
    {
        while (true)
        {
            salida.Write(pregunta);
            var respuesta = (entrada.ReadLine() ?? throw new EndOfStreamException("Se cerró la entrada.")).Trim().Trim((char)0xFEFF).Trim();
            if (respuesta.Length == 0 && !permitirVacio)
            {
                salida.WriteLine("  Este dato es obligatorio.");
                continue;
            }

            if (validar(respuesta) is { } error)
            {
                salida.WriteLine($"  {error}");
                continue;
            }

            return respuesta;
        }
    }

    private bool SiNo(string pregunta) =>
        Preguntar(pregunta, t => t.ToUpperInvariant() is "S" or "SI" or "SÍ" or "N" or "NO" ? null : "Responda S o N.")
            .ToUpperInvariant().StartsWith('S');

    private static DateOnly? Fecha(string texto) =>
        DateOnly.TryParseExact(texto, ["d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
            ? fecha
            : null;
}
