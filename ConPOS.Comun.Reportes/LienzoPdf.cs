using System.Globalization;
using System.Text;

namespace ConPOS.Comun.Reportes;

/// <summary>
/// Lienzo PDF 1.4 de dibujo libre (texto, líneas y rectángulos en coordenadas tomadas desde arriba), para documentos
/// que no son tablas —como el comprobante de entrega con su bloque de firmas—. Usa Helvetica con codificación WinAnsi,
/// sin librerías de terceros. Las métricas de ancho salen de <see cref="ExportadorPdf.Medir"/>.
/// </summary>
internal sealed class LienzoPdf(float ancho, float alto)
{
    private readonly List<StringBuilder> _paginas = [];
    private StringBuilder _pagina = null!;

    public float Ancho => ancho;
    public float Alto => alto;

    public void NuevaPagina()
    {
        _pagina = new StringBuilder();
        _paginas.Add(_pagina);
    }

    /// <summary>Escribe texto con la base en (x, yDesdeArriba). gris: 0 = negro, 0.4 = gris.</summary>
    public void Texto(float x, float yDesdeArriba, string texto, bool negrita, float tamano, float gris = 0f) =>
        _pagina.Append(CultureInfo.InvariantCulture,
            $"BT {gris:0.##} g /{(negrita ? "F2" : "F1")} {tamano:0.##} Tf {x:0.##} {alto - yDesdeArriba:0.##} Td ({Escapar(texto)}) Tj ET\n");

    public void TextoDerecha(float xDerecha, float yDesdeArriba, string texto, bool negrita, float tamano, float gris = 0f) =>
        Texto(xDerecha - ExportadorPdf.Medir(texto, negrita, tamano), yDesdeArriba, texto, negrita, tamano, gris);

    public void TextoCentrado(float yDesdeArriba, string texto, bool negrita, float tamano, float gris = 0f) =>
        Texto((ancho - ExportadorPdf.Medir(texto, negrita, tamano)) / 2, yDesdeArriba, texto, negrita, tamano, gris);

    public void Linea(float x1, float y1, float x2, float y2, float grosor) =>
        _pagina.Append(CultureInfo.InvariantCulture,
            $"{grosor:0.##} w 0 G {x1:0.##} {alto - y1:0.##} m {x2:0.##} {alto - y2:0.##} l S\n");

    /// <summary>Rectángulo relleno, con la esquina superior izquierda en (x, yDesdeArriba).</summary>
    public void Rectangulo(float x, float yDesdeArriba, float anchoRect, float altoRect, float gris) =>
        _pagina.Append(CultureInfo.InvariantCulture,
            $"{gris:0.##} g {x:0.##} {alto - yDesdeArriba - altoRect:0.##} {anchoRect:0.##} {altoRect:0.##} re f 0 g\n");

    /// <summary>Dibuja un código de barras Code 128 desde (x, yDesdeArriba); une barras contiguas en un solo rectángulo.</summary>
    public void CodigoBarras(float x, float yDesdeArriba, float anchoModulo, float altoBarras, bool[] modulos)
    {
        var i = 0;
        while (i < modulos.Length)
        {
            if (!modulos[i])
            {
                i++;
                continue;
            }

            var inicio = i;
            while (i < modulos.Length && modulos[i])
            {
                i++;
            }

            Rectangulo(x + inicio * anchoModulo, yDesdeArriba, (i - inicio) * anchoModulo, altoBarras, 0f);
        }
    }

    public byte[] Serializar(string titulo)
    {
        using var salida = new MemoryStream();
        var desplazamientos = new List<long>();
        var latin = Encoding.Latin1;

        void Objeto(string contenido)
        {
            desplazamientos.Add(salida.Position);
            salida.Write(latin.GetBytes($"{desplazamientos.Count} 0 obj\n{contenido}\nendobj\n"));
        }

        salida.Write(latin.GetBytes("%PDF-1.4\n%âãÏÓ\n"));

        // 1 catálogo, 2 páginas, 3 y 4 fuentes, 5 información; luego página y contenido por cada página.
        const int primeraPagina = 6;
        var hijos = string.Join(" ", Enumerable.Range(0, _paginas.Count).Select(i => $"{primeraPagina + 2 * i} 0 R"));
        Objeto("<< /Type /Catalog /Pages 2 0 R >>");
        Objeto($"<< /Type /Pages /Kids [{hijos}] /Count {_paginas.Count} >>");
        Objeto("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Objeto("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        Objeto($"<< /Title ({Escapar(titulo)}) /Producer (ConPOS) >>");

        foreach (var pagina in _paginas)
        {
            var numero = desplazamientos.Count + 1;
            Objeto(string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {ancho:0.##} {alto:0.##}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {numero + 1} 0 R >>"));
            var contenido = pagina.ToString();
            Objeto($"<< /Length {latin.GetByteCount(contenido)} >>\nstream\n{contenido}endstream");
        }

        var inicioXref = salida.Position;
        var xref = new StringBuilder($"xref\n0 {desplazamientos.Count + 1}\n0000000000 65535 f \n");
        foreach (var d in desplazamientos)
        {
            xref.Append(CultureInfo.InvariantCulture, $"{d:D10} 00000 n \n");
        }

        xref.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {desplazamientos.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{inicioXref}\n%%EOF\n");
        salida.Write(latin.GetBytes(xref.ToString()));
        return salida.ToArray();
    }

    /// <summary>Texto literal del PDF en WinAnsi (Windows-1252), con ( ) \ escapados.</summary>
    private static string Escapar(string texto)
    {
        var sb = new StringBuilder(texto.Length + 8);
        foreach (var c in texto)
        {
            var b = ByteWinAnsi(c);
            if (b is (byte)'(' or (byte)')' or (byte)'\\')
            {
                sb.Append('\\').Append((char)b);
            }
            else if (b is < 32 or > 126)
            {
                sb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
            }
            else
            {
                sb.Append((char)b);
            }
        }

        return sb.ToString();
    }

    private static byte ByteWinAnsi(char c) => c switch
    {
        >= ' ' and <= '~' => (byte)c,
        >= ' ' and <= 'ÿ' => (byte)c,
        '€' => 0x80,
        '…' => 0x85,
        '‘' => 0x91,
        '’' => 0x92,
        '“' => 0x93,
        '”' => 0x94,
        '•' => 0x95,
        '–' => 0x96,
        '—' => 0x97,
        _ => (byte)'?',
    };
}
