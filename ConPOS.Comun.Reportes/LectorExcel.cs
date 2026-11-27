using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ConPOS.Comun.Reportes;

/// <summary>
/// Lee la primera hoja de un libro .xlsx (Office Open XML) sin librerías de terceros: textos compartidos, texto en línea,
/// números y booleanos. Devuelve las filas como texto, con las columnas en su posición (las celdas vacías quedan en "").
/// Las fórmulas se leen por su último valor calculado.
/// </summary>
public static class LectorExcel
{
    private static readonly XNamespace Hoja = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Relaciones = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace RelacionesPaquete = "http://schemas.openxmlformats.org/package/2006/relationships";

    public const int MaximoFilas = 20_000;

    /// <exception cref="FormatException">El archivo no es un libro de Excel válido.</exception>
    public static IReadOnlyList<IReadOnlyList<string>> LeerPrimeraHoja(Stream xlsx)
    {
        try
        {
            using var zip = new ZipArchive(xlsx, ZipArchiveMode.Read, leaveOpen: true);
            var compartidos = LeerCompartidos(zip);
            var hoja = RutaPrimeraHoja(zip);
            var documento = Cargar(zip, hoja) ?? throw new FormatException("El libro no tiene hojas.");

            var filas = new List<IReadOnlyList<string>>();
            foreach (var fila in documento.Descendants(Hoja + "row"))
            {
                if (filas.Count >= MaximoFilas)
                {
                    throw new FormatException($"El archivo tiene más de {MaximoFilas:N0} filas.");
                }

                var celdas = new List<string>();
                foreach (var celda in fila.Elements(Hoja + "c"))
                {
                    var columna = celda.Attribute("r") is { } referencia ? Columna(referencia.Value) : celdas.Count;
                    while (celdas.Count < columna)
                    {
                        celdas.Add(string.Empty);
                    }

                    celdas.Add(Valor(celda, compartidos));
                }

                // Excel puede escribir filas vacías con formato: se ignoran al final.
                filas.Add(celdas);
            }

            while (filas.Count > 0 && filas[^1].All(string.IsNullOrWhiteSpace))
            {
                filas.RemoveAt(filas.Count - 1);
            }

            return filas;
        }
        catch (InvalidDataException ex)
        {
            throw new FormatException("El archivo no es un libro de Excel (.xlsx).", ex);
        }
        catch (System.Xml.XmlException ex)
        {
            throw new FormatException("El libro de Excel está dañado.", ex);
        }
    }

    /// <summary>"C7" → 2 (columna en base 0).</summary>
    public static int Columna(string referencia)
    {
        var numero = 0;
        foreach (var c in referencia)
        {
            if (!char.IsAsciiLetter(c))
            {
                break;
            }

            numero = numero * 26 + (char.ToUpperInvariant(c) - 'A' + 1);
        }

        return Math.Max(0, numero - 1);
    }

    private static string Valor(XElement celda, IReadOnlyList<string> compartidos)
    {
        var tipo = celda.Attribute("t")?.Value;
        if (tipo == "inlineStr")
        {
            return string.Concat(celda.Descendants(Hoja + "t").Select(t => t.Value)).Trim();
        }

        var valor = celda.Element(Hoja + "v")?.Value ?? string.Empty;
        return tipo switch
        {
            "s" => int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i >= 0 && i < compartidos.Count ? compartidos[i].Trim() : string.Empty,
            "b" => valor == "1" ? "SI" : "NO",
            _ => valor.Trim(),
        };
    }

    private static IReadOnlyList<string> LeerCompartidos(ZipArchive zip) =>
        Cargar(zip, "xl/sharedStrings.xml") is { } documento
            ? documento.Root!.Elements(Hoja + "si").Select(si => string.Concat(si.Descendants(Hoja + "t").Select(t => t.Value))).ToList()
            : [];

    private static string RutaPrimeraHoja(ZipArchive zip)
    {
        var libro = Cargar(zip, "xl/workbook.xml") ?? throw new FormatException("El archivo no es un libro de Excel (.xlsx).");
        var id = libro.Descendants(Hoja + "sheet").FirstOrDefault()?.Attribute(Relaciones + "id")?.Value;
        var destino = id is null
            ? null
            : Cargar(zip, "xl/_rels/workbook.xml.rels")?.Root?.Elements(RelacionesPaquete + "Relationship")
                .FirstOrDefault(r => r.Attribute("Id")?.Value == id)?.Attribute("Target")?.Value;
        return destino is null
            ? "xl/worksheets/sheet1.xml"
            : destino.StartsWith('/') ? destino.TrimStart('/') : "xl/" + destino;
    }

    private static XDocument? Cargar(ZipArchive zip, string ruta)
    {
        var entrada = zip.GetEntry(ruta);
        if (entrada is null)
        {
            return null;
        }

        using var flujo = entrada.Open();
        return XDocument.Load(flujo);
    }
}
