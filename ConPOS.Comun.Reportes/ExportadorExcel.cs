using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Reportes;

/// <summary>
/// Libro de Excel (.xlsx, Office Open XML) escrito directamente, sin librerías de terceros: una hoja por sección,
/// con encabezado en negrita, números como números (se pueden sumar) y fechas como fechas.
/// </summary>
public static class ExportadorExcel
{
    public const string TipoContenido = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // Estilos (índices en cellXfs): 0 normal, 1 negrita, 2 moneda, 3 entero, 4 cantidad, 5 porcentaje, 6 fecha, 7 fecha y hora,
    // 8 moneda en negrita, 9 entero en negrita, 10 cantidad en negrita, 11 título.
    private const int Negrita = 1, Titulo = 11, DesplazamientoTotales = 6;

    public static byte[] Generar(DocumentoReporte documento)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            var secciones = documento.Secciones.Count > 0 ? documento.Secciones : [new SeccionReporte(documento.Titulo, [new ColumnaReporte("Sin datos")], [])];
            var nombres = NombresDeHoja(secciones);

            Escribir(zip, "[Content_Types].xml", TiposDeContenido(secciones.Count));
            Escribir(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Escribir(zip, "xl/workbook.xml", Libro(nombres));
            Escribir(zip, "xl/_rels/workbook.xml.rels", RelacionesLibro(secciones.Count));
            Escribir(zip, "xl/styles.xml", Estilos);
            for (var i = 0; i < secciones.Count; i++)
            {
                Escribir(zip, $"xl/worksheets/sheet{i + 1}.xml", Hoja(documento, secciones[i]));
            }
        }

        return memoria.ToArray();
    }

    private static void Escribir(ZipArchive zip, string ruta, string contenido)
    {
        using var flujo = zip.CreateEntry(ruta, CompressionLevel.Optimal).Open();
        var bytes = new UTF8Encoding(false).GetBytes(contenido);
        flujo.Write(bytes);
    }

    private static List<string> NombresDeHoja(IReadOnlyList<SeccionReporte> secciones)
    {
        var usados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nombres = new List<string>();
        foreach (var seccion in secciones)
        {
            var limpio = new string(seccion.Titulo.Where(c => !"[]:*?/\\".Contains(c)).ToArray()).Trim();
            limpio = limpio.Length == 0 ? "Hoja" : limpio[..Math.Min(limpio.Length, 28)];
            var nombre = limpio;
            for (var n = 2; !usados.Add(nombre); n++)
            {
                nombre = $"{limpio} {n}";
            }

            nombres.Add(nombre);
        }

        return nombres;
    }

    private static string TiposDeContenido(int hojas)
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        sb.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/>""");
        sb.Append("""<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        sb.Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        for (var i = 1; i <= hojas; i++)
        {
            sb.Append($"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }

        return sb.Append("</Types>").ToString();
    }

    private static string Libro(IReadOnlyList<string> nombres)
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
        for (var i = 0; i < nombres.Count; i++)
        {
            sb.Append($"""<sheet name="{Xml(nombres[i])}" sheetId="{i + 1}" r:id="rId{i + 1}"/>""");
        }

        return sb.Append("</sheets></workbook>").ToString();
    }

    private static string RelacionesLibro(int hojas)
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var i = 1; i <= hojas; i++)
        {
            sb.Append($"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i}.xml"/>""");
        }

        sb.Append($"""<Relationship Id="rId{hojas + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        return sb.Append("</Relationships>").ToString();
    }

    private const string Estilos =
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""" +
        """<numFmts count="5"><numFmt numFmtId="164" formatCode="#,##0.00"/><numFmt numFmtId="165" formatCode="#,##0.####"/><numFmt numFmtId="166" formatCode="0.00&quot; %&quot;"/><numFmt numFmtId="167" formatCode="dd/mm/yyyy"/><numFmt numFmtId="168" formatCode="dd/mm/yyyy hh:mm"/></numFmts>""" +
        """<fonts count="3"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="14"/><name val="Calibri"/></font></fonts>""" +
        """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""" +
        """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""" +
        """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""" +
        """<cellXfs count="12">""" +
        """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""" +
        """<xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>""" +
        """<xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""" +
        """<xf numFmtId="3" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""" +
        """<xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""" +
        """<xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""" +
        """<xf numFmtId="167" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""" +
        """<xf numFmtId="168" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""" +
        """<xf numFmtId="164" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/>""" +
        """<xf numFmtId="3" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/>""" +
        """<xf numFmtId="165" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/>""" +
        """<xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/>""" +
        """</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

    private static string Hoja(DocumentoReporte documento, SeccionReporte seccion)
    {
        var columnas = Math.Max(seccion.Columnas.Count, 1);
        var anchos = new double[columnas];
        for (var c = 0; c < seccion.Columnas.Count; c++)
        {
            var maximo = seccion.Columnas[c].Titulo.Length;
            foreach (var valores in seccion.Filas.Take(500))
            {
                maximo = Math.Max(maximo, FormatoReporte.Texto(c < valores.Count ? valores[c] : null, seccion.Columnas[c].Tipo).Length);
            }

            anchos[c] = Math.Clamp(maximo + 2, 8, 60);
        }

        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cols>""");
        for (var c = 0; c < columnas; c++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"""<col min="{c + 1}" max="{c + 1}" width="{anchos[c]:0.#}" customWidth="1"/>""");
        }

        sb.Append("</cols><sheetData>");
        var fila = 1;
        AgregarFila(sb, fila++, [(documento.Titulo, Titulo)]);
        AgregarFila(sb, fila++, [($"{documento.Empresa} · {documento.Periodo}", 0)]);
        AgregarFila(sb, fila++, [($"Generado: {documento.GeneradoEn.ToOffset(HoraDominicana.Desfase):dd/MM/yyyy HH:mm}", 0)]);
        foreach (var aviso in documento.Avisos)
        {
            AgregarFila(sb, fila++, [($"Aviso: {aviso}", Negrita)]);
        }

        if (documento.Secciones.Count > 1)
        {
            AgregarFila(sb, fila++, [(seccion.Titulo, Negrita)]);
        }

        fila++;
        sb.Append(CultureInfo.InvariantCulture, $"<row r=\"{fila}\">");
        for (var c = 0; c < seccion.Columnas.Count; c++)
        {
            sb.Append(CeldaTexto(c, fila, seccion.Columnas[c].Titulo, Negrita));
        }

        sb.Append("</row>");
        fila++;

        foreach (var valores in seccion.Filas)
        {
            AgregarValores(sb, fila++, seccion.Columnas, valores, negrita: false);
        }

        if (seccion.Totales is { } totales)
        {
            AgregarValores(sb, fila, seccion.Columnas, totales, negrita: true);
        }

        return sb.Append("</sheetData></worksheet>").ToString();
    }

    private static void AgregarFila(StringBuilder sb, int fila, IReadOnlyList<(string Texto, int Estilo)> celdas)
    {
        sb.Append(CultureInfo.InvariantCulture, $"<row r=\"{fila}\">");
        for (var c = 0; c < celdas.Count; c++)
        {
            sb.Append(CeldaTexto(c, fila, celdas[c].Texto, celdas[c].Estilo));
        }

        sb.Append("</row>");
    }

    private static void AgregarValores(StringBuilder sb, int fila, IReadOnlyList<ColumnaReporte> columnas, IReadOnlyList<object?> valores, bool negrita)
    {
        sb.Append(CultureInfo.InvariantCulture, $"<row r=\"{fila}\">");
        for (var c = 0; c < columnas.Count && c < valores.Count; c++)
        {
            var valor = valores[c];
            var tipo = columnas[c].Tipo;
            var celda = valor switch
            {
                null => string.Empty,
                string s => CeldaTexto(c, fila, s, negrita ? Negrita : 0),
                decimal or int or long => CeldaNumero(c, fila, Convert.ToDecimal(valor, CultureInfo.InvariantCulture), EstiloNumero(tipo, negrita)),
                DateOnly d => CeldaNumero(c, fila, (decimal)(d.ToDateTime(TimeOnly.MinValue) - new DateTime(1899, 12, 30)).TotalDays, 6),
                DateTimeOffset f => CeldaNumero(c, fila, (decimal)(f.ToOffset(HoraDominicana.Desfase).DateTime - new DateTime(1899, 12, 30)).TotalDays,
                    tipo == TipoColumna.Fecha ? 6 : 7),
                _ => CeldaTexto(c, fila, FormatoReporte.Texto(valor, tipo), negrita ? Negrita : 0),
            };
            sb.Append(celda);
        }

        sb.Append("</row>");
    }

    private static int EstiloNumero(TipoColumna tipo, bool negrita) => tipo switch
    {
        TipoColumna.Entero => 3,
        TipoColumna.Cantidad => 4,
        TipoColumna.Porcentaje => 5,
        _ => 2,
    } + (negrita && tipo is not TipoColumna.Porcentaje ? DesplazamientoTotales : 0);

    private static string Referencia(int columna, int fila)
    {
        var letras = string.Empty;
        for (var n = columna + 1; n > 0; n = (n - 1) / 26)
        {
            letras = (char)('A' + (n - 1) % 26) + letras;
        }

        return letras + fila.ToString(CultureInfo.InvariantCulture);
    }

    private static string CeldaTexto(int columna, int fila, string texto, int estilo) =>
        $"<c r=\"{Referencia(columna, fila)}\" t=\"inlineStr\"{(estilo > 0 ? $" s=\"{estilo}\"" : "")}><is><t xml:space=\"preserve\">{Xml(texto)}</t></is></c>";

    private static string CeldaNumero(int columna, int fila, decimal valor, int estilo) =>
        string.Create(CultureInfo.InvariantCulture, $"<c r=\"{Referencia(columna, fila)}\" s=\"{estilo}\"><v>{valor}</v></c>");

    /// <summary>Escapa el texto y quita los caracteres de control que XML no admite.</summary>
    private static string Xml(string texto) =>
        SecurityElement.Escape(new string(texto.Where(c => c >= ' ' || c is '\t' or '\n' or '\r').ToArray()))!;
}
