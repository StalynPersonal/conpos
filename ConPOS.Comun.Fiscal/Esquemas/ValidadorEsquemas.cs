using System.Collections.Concurrent;
using System.Xml;
using System.Xml.Schema;

namespace ConPOS.Comun.Fiscal.Esquemas;

/// <summary>Valida un XML contra el XSD oficial de la DGII (embebido en el ensamblado).</summary>
public static class ValidadorEsquemas
{
    public const string Rfce = "RFCE32";
    public const string Anecf = "ANECF";
    public const string Semilla = "Semilla";

    private static readonly ConcurrentDictionary<string, XmlSchemaSet> Cache = new();

    public static string EsquemaEcf(int tipo) => $"ECF{tipo}";

    /// <summary>Devuelve los errores encontrados (vacío si el XML es válido).</summary>
    public static IReadOnlyList<string> Validar(string xml, string esquema)
    {
        var errores = new List<string>();
        var opciones = new XmlReaderSettings
        {
            ValidationType = ValidationType.Schema,
            Schemas = Cache.GetOrAdd(esquema, Cargar),
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
        opciones.ValidationEventHandler += (_, e) => errores.Add($"Línea {e.Exception.LineNumber}: {e.Message}");

        try
        {
            using var lector = XmlReader.Create(new StringReader(xml), opciones);
            while (lector.Read())
            {
            }
        }
        catch (XmlException ex)
        {
            errores.Add(ex.Message);
        }

        return errores;
    }

    private static XmlSchemaSet Cargar(string esquema)
    {
        var nombre = $"ConPOS.Esquemas.{esquema}.xsd";
        using var flujo = typeof(ValidadorEsquemas).Assembly.GetManifestResourceStream(nombre)
            ?? throw new InvalidOperationException($"No se encontró el esquema {esquema}.");
        var conjunto = new XmlSchemaSet { XmlResolver = null };
        using var lector = XmlReader.Create(flujo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        conjunto.Add(null, lector);
        conjunto.Compile();
        return conjunto;
    }
}
