using System.Globalization;
using System.Text;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Reportes;

/// <summary>
/// PDF (1.4) escrito directamente, sin librerías de terceros ni impresora virtual: hoja carta, Helvetica (fuente
/// estándar del PDF, no se incrusta) con codificación WinAnsi para los acentos y la ñ. Las tablas se paginan solas,
/// repiten el encabezado en cada página y llevan "Página X de N". Con más de 6 columnas la hoja va apaisada.
/// </summary>
public static class ExportadorPdf
{
    public const string TipoContenido = "application/pdf";

    private const float Margen = 36f, TamanoTexto = 8f, AltoFila = 11f, Relleno = 3f;

    public static byte[] Generar(DocumentoReporte documento)
    {
        var apaisada = documento.Secciones.Any(s => s.Columnas.Count > 6);
        var (ancho, alto) = apaisada ? (792f, 612f) : (612f, 792f);
        var paginas = new Maquetador(documento, ancho, alto).Maquetar();
        return Escribir(paginas, ancho, alto, documento.Titulo);
    }

    // ---------------------------------------------------------------- Maquetación

    private sealed class Maquetador(DocumentoReporte documento, float ancho, float alto)
    {
        private readonly List<StringBuilder> _paginas = [];
        private StringBuilder _actual = null!;
        private float _y;

        private float AnchoUtil => ancho - 2 * Margen;

        public List<StringBuilder> Maquetar()
        {
            NuevaPagina(primera: true);
            foreach (var aviso in documento.Avisos)
            {
                Asegurar(AltoFila + 2);
                Texto(Margen, _y, $"Aviso: {aviso}", true, 9, 0.70f, 0.11f, 0.11f);
                _y -= AltoFila + 2;
            }

            foreach (var seccion in documento.Secciones)
            {
                Seccion(seccion);
            }

            if (documento.Secciones.Count == 0)
            {
                Texto(Margen, _y, "Sin datos para el período.", false, 9);
            }

            // Pie con el número de página (ya se sabe cuántas hay).
            for (var i = 0; i < _paginas.Count; i++)
            {
                _actual = _paginas[i];
                var pie = $"Página {i + 1} de {_paginas.Count}";
                Texto(ancho - Margen - Medir(pie, false, 8), Margen - 18, pie, false, 8, 0.4f, 0.4f, 0.4f);
                Texto(Margen, Margen - 18, $"ConPOS · {documento.Empresa}", false, 8, 0.4f, 0.4f, 0.4f);
            }

            return _paginas;
        }

        private void NuevaPagina(bool primera = false)
        {
            _actual = new StringBuilder();
            _paginas.Add(_actual);
            _y = alto - Margen;
            Texto(Margen, _y - 12, documento.Titulo, true, primera ? 15 : 11);
            _y -= primera ? 30 : 22;
            if (primera)
            {
                Texto(Margen, _y, $"{documento.Empresa} · {documento.Periodo}", false, 9);
                _y -= 12;
                Texto(Margen, _y, $"Generado: {documento.GeneradoEn.ToOffset(HoraDominicana.Desfase):dd/MM/yyyy HH:mm}", false, 8, 0.4f, 0.4f, 0.4f);
                _y -= 18;
            }
        }

        private void Asegurar(float espacio)
        {
            if (_y - espacio < Margen)
            {
                NuevaPagina();
            }
        }

        private void Seccion(SeccionReporte seccion)
        {
            var anchos = AnchosDeColumna(seccion);
            Asegurar(AltoFila * 4);
            if (documento.Secciones.Count > 1 || !string.Equals(seccion.Titulo, documento.Titulo, StringComparison.Ordinal))
            {
                Texto(Margen, _y - 10, seccion.Titulo, true, 10);
                _y -= 18;
            }

            Encabezado(seccion, anchos);
            if (seccion.Filas.Count == 0)
            {
                Texto(Margen + Relleno, _y - 8, "Sin datos para el período.", false, TamanoTexto);
                _y -= AltoFila;
            }

            foreach (var fila in seccion.Filas)
            {
                if (_y - AltoFila < Margen)
                {
                    NuevaPagina();
                    Encabezado(seccion, anchos);
                }

                Fila(seccion, anchos, fila, negrita: false);
            }

            if (seccion.Totales is { } totales)
            {
                Asegurar(AltoFila + 2);
                _actual.Append(CultureInfo.InvariantCulture, $"0.5 w 0 G {Margen:0.##} {_y:0.##} m {Margen + anchos.Sum():0.##} {_y:0.##} l S\n");
                Fila(seccion, anchos, totales, negrita: true);
            }

            _y -= 14;
        }

        private void Encabezado(SeccionReporte seccion, float[] anchos)
        {
            _actual.Append(CultureInfo.InvariantCulture, $"0.9 g {Margen:0.##} {_y - AltoFila - 1:0.##} {anchos.Sum():0.##} {AltoFila + 1:0.##} re f 0 g\n");
            var x = Margen;
            for (var c = 0; c < seccion.Columnas.Count; c++)
            {
                var columna = seccion.Columnas[c];
                Celda(x, anchos[c], columna.Titulo, columna.AlineadaDerecha, negrita: true);
                x += anchos[c];
            }

            _y -= AltoFila + 2;
        }

        private void Fila(SeccionReporte seccion, float[] anchos, IReadOnlyList<object?> valores, bool negrita)
        {
            var x = Margen;
            for (var c = 0; c < seccion.Columnas.Count; c++)
            {
                var columna = seccion.Columnas[c];
                var texto = FormatoReporte.Texto(c < valores.Count ? valores[c] : null, columna.Tipo);
                Celda(x, anchos[c], texto, columna.AlineadaDerecha, negrita);
                x += anchos[c];
            }

            _y -= AltoFila;
        }

        private void Celda(float x, float anchoColumna, string texto, bool derecha, bool negrita)
        {
            texto = Recortar(texto, anchoColumna - 2 * Relleno, negrita);
            var posicion = derecha ? x + anchoColumna - Relleno - Medir(texto, negrita, TamanoTexto) : x + Relleno;
            Texto(posicion, _y - 8, texto, negrita, TamanoTexto);
        }

        /// <summary>Ancho natural de cada columna; si no caben, se achican las de texto más anchas.</summary>
        private float[] AnchosDeColumna(SeccionReporte seccion)
        {
            var n = seccion.Columnas.Count;
            var anchos = new float[n];
            for (var c = 0; c < n; c++)
            {
                var columna = seccion.Columnas[c];
                var maximo = Medir(columna.Titulo, true, TamanoTexto);
                foreach (var fila in seccion.Filas.Take(1000).Concat(seccion.Totales is { } t ? [t] : []))
                {
                    maximo = Math.Max(maximo, Medir(FormatoReporte.Texto(c < fila.Count ? fila[c] : null, columna.Tipo), true, TamanoTexto));
                }

                anchos[c] = maximo + 2 * Relleno;
            }

            var exceso = anchos.Sum() - AnchoUtil;
            while (exceso > 0.5f)
            {
                var candidatas = Enumerable.Range(0, n).Where(c => !seccion.Columnas[c].AlineadaDerecha && anchos[c] > 40).ToList();
                if (candidatas.Count == 0)
                {
                    var factor = AnchoUtil / anchos.Sum();
                    return anchos.Select(a => a * factor).ToArray();
                }

                var mayor = candidatas.MaxBy(c => anchos[c]);
                var recorte = Math.Min(exceso, anchos[mayor] - 40);
                anchos[mayor] -= recorte;
                exceso -= recorte;
            }

            return anchos;
        }

        private static string Recortar(string texto, float disponible, bool negrita)
        {
            disponible += 0.01f; // el valor más ancho de la columna cabe justo: que el redondeo de float no lo recorte
            if (Medir(texto, negrita, TamanoTexto) <= disponible)
            {
                return texto;
            }

            while (texto.Length > 0 && Medir(texto + "...", negrita, TamanoTexto) > disponible)
            {
                texto = texto[..^1];
            }

            return texto + "...";
        }

        private void Texto(float x, float y, string texto, bool negrita, float tamano, float r = 0, float g = 0, float b = 0) =>
            _actual.Append(CultureInfo.InvariantCulture,
                $"BT {r:0.##} {g:0.##} {b:0.##} rg /{(negrita ? "F2" : "F1")} {tamano:0.##} Tf {x:0.##} {y:0.##} Td ({Escapar(texto)}) Tj ET\n");
    }

    // ---------------------------------------------------------------- Métricas de Helvetica (milésimas del cuerpo)

    private static readonly short[] Normal = Metricas(
        "278 278 355 556 556 889 667 191 333 333 389 584 278 333 278 278 556 556 556 556 556 556 556 556 556 556 278 278 584 584 584 556 " +
        "1015 667 667 722 722 667 611 778 722 278 500 667 556 833 722 778 667 778 722 667 611 722 667 944 667 667 611 278 278 278 469 556 " +
        "333 556 556 500 556 556 278 556 556 222 222 500 222 833 556 556 556 556 333 500 278 556 500 722 500 500 500 334 260 334 584");

    private static readonly short[] Negrita = Metricas(
        "278 333 474 556 556 889 722 238 333 333 389 584 278 333 278 278 556 556 556 556 556 556 556 556 556 556 333 333 584 584 584 611 " +
        "975 722 722 722 722 667 611 778 722 278 556 722 611 833 722 778 667 778 722 667 611 722 667 944 667 667 611 333 278 333 584 556 " +
        "333 556 611 556 611 556 333 611 611 278 278 556 278 889 611 611 611 611 389 556 333 611 556 778 556 556 500 389 280 389 584");

    private static short[] Metricas(string lista) => lista.Split(' ').Select(short.Parse).ToArray();

    public static float Medir(string texto, bool negrita, float tamano)
    {
        var tabla = negrita ? Negrita : Normal;
        var total = 0;
        foreach (var caracter in texto)
        {
            var c = caracter <= '~' ? caracter : FormatoReporte.SinAcentos(caracter.ToString())[0]; // á → a, Ñ → N: mismo ancho
            total += c is >= ' ' and <= '~' ? tabla[c - ' '] : 556;
        }

        return total * tamano / 1000f;
    }

    // ---------------------------------------------------------------- Escritura del archivo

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
        >= ' ' and <= 'ÿ' => (byte)c,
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

    private static byte[] Escribir(List<StringBuilder> paginas, float ancho, float alto, string titulo)
    {
        using var salida = new MemoryStream();
        var desplazamientos = new List<long>();
        var latin = Encoding.Latin1;

        void Objeto(string contenido)
        {
            desplazamientos.Add(salida.Position);
            var bytes = latin.GetBytes($"{desplazamientos.Count} 0 obj\n{contenido}\nendobj\n");
            salida.Write(bytes);
        }

        salida.Write(latin.GetBytes("%PDF-1.4\n%âãÏÓ\n"));

        // 1 catálogo, 2 páginas, 3 y 4 fuentes, 5 información; luego página y contenido por cada página.
        var primeraPagina = 6;
        var hijos = string.Join(" ", Enumerable.Range(0, paginas.Count).Select(i => $"{primeraPagina + 2 * i} 0 R"));
        Objeto("<< /Type /Catalog /Pages 2 0 R >>");
        Objeto($"<< /Type /Pages /Kids [{hijos}] /Count {paginas.Count} >>");
        Objeto("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Objeto("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        Objeto($"<< /Title ({Escapar(titulo)}) /Producer (ConPOS) >>");

        foreach (var pagina in paginas)
        {
            var numero = desplazamientos.Count + 1;
            Objeto(string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {ancho:0} {alto:0}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {numero + 1} 0 R >>"));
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
}
