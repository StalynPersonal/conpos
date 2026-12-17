using System.Globalization;
using System.Text;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Reportes;

/// <summary>Una fila "Etiqueta: Valor" del encabezado del documento.</summary>
public sealed record FilaEncabezadoDoc(string Etiqueta, string Valor);

/// <summary>Una línea del documento de compra (orden o recepción).</summary>
public sealed record LineaDocumentoCompra(string Codigo, string Descripcion, decimal Cantidad, decimal Costo, decimal Subtotal, decimal Itbis = 0m);

/// <summary>Un total del pie (Subtotal, ITBIS, Total, A pagar...). <paramref name="Fuerte"/> lo pone en negrita.</summary>
public sealed record TotalDocumentoCompra(string Etiqueta, decimal Valor, bool Fuerte = false);

/// <summary>Un bloque de texto con título (notas de la orden, aviso de diferencia autorizada...).</summary>
public sealed record BloqueNota(string Titulo, string Texto);

/// <summary>Datos para imprimir una orden de compra o una recepción de mercancía.</summary>
public sealed record DatosDocumentoCompra(
    string EmpresaNombre,
    string? EmpresaRnc,
    string? EmpresaDireccion,
    string? EmpresaTelefono,
    string Titulo,
    string Numero,
    DateTimeOffset Fecha,
    IReadOnlyList<FilaEncabezadoDoc> Encabezado,
    bool MostrarItbis,
    IReadOnlyList<LineaDocumentoCompra> Lineas,
    IReadOnlyList<TotalDocumentoCompra> Totales,
    IReadOnlyList<BloqueNota> Notas,
    string PieLegal);

/// <summary>
/// Documento interno de compras en PDF (sin librerías de terceros): orden de compra o recepción de mercancía,
/// en carta 8½×11 (pagina si hay muchas líneas) o tira térmica de 80 mm. No es un comprobante fiscal.
/// </summary>
public static class DocumentoCompraPdf
{
    public const string TipoContenido = "application/pdf";

    public static byte[] Generar(DatosDocumentoCompra datos, FormatoComprobante formato) =>
        formato == FormatoComprobante.Termico ? Termico(datos) : Carta(datos);

    // ---------------------------------------------------------------- Carta 8½×11

    private static byte[] Carta(DatosDocumentoCompra d)
    {
        const float ancho = 612f, alto = 792f, margen = 48f;
        var util = ancho - 2 * margen;
        var lienzo = new LienzoPdf(ancho, alto);
        lienzo.NuevaPagina();
        var y = Encabezado(lienzo, d, margen, ancho, util);

        // Anchos de las columnas numéricas (de derecha a izquierda).
        var cols = d.MostrarItbis ? new[] { 75f, 85f, 75f, 60f } : new[] { 90f, 90f, 70f };
        var bordes = BordesColumnas(margen, util, cols); // [descEnd, cantR, costoR, subtotalR, (itbisR)]

        y = TituloTabla(lienzo, d, margen, util, y, bordes);
        foreach (var l in d.Lineas)
        {
            if (y > alto - margen - 24)
            {
                lienzo.NuevaPagina();
                y = margen;
                y = TituloTabla(lienzo, d, margen, util, y, bordes);
            }

            var descAncho = bordes[0] - margen - 8;
            lienzo.Texto(margen + 4, y + 10, Recortar($"{l.Codigo} · {l.Descripcion}", descAncho, false, 9), false, 9);
            lienzo.TextoDerecha(bordes[1], y + 10, l.Cantidad.ToString("0.####", CultureInfo.InvariantCulture), false, 9);
            lienzo.TextoDerecha(bordes[2], y + 10, Monto(l.Costo), false, 9);
            lienzo.TextoDerecha(bordes[3], y + 10, Monto(l.Subtotal), false, 9);
            if (d.MostrarItbis)
            {
                lienzo.TextoDerecha(bordes[4], y + 10, Monto(l.Itbis), false, 9);
            }

            y += 15;
        }

        lienzo.Linea(margen, y, margen + util, y, 0.8f);
        y += 8;

        // Totales (alineados a la derecha).
        foreach (var t in d.Totales)
        {
            lienzo.TextoDerecha(margen + util - 95, y + 10, t.Etiqueta, t.Fuerte, 10);
            lienzo.TextoDerecha(margen + util, y + 10, Monto(t.Valor), t.Fuerte, 10);
            y += 15;
        }

        // Bloques de notas.
        foreach (var nota in d.Notas.Where(n => !string.IsNullOrWhiteSpace(n.Texto)))
        {
            y += 10;
            lienzo.Texto(margen, y, nota.Titulo, true, 10);
            y += 14;
            foreach (var linea in Envolver(nota.Texto, util, 9))
            {
                lienzo.Texto(margen, y, linea, false, 9);
                y += 12;
            }
        }

        lienzo.Texto(margen, alto - margen + 14, d.PieLegal, false, 8, 0.5f);
        return lienzo.Serializar($"{d.Titulo} {d.Numero}");
    }

    private static float Encabezado(LienzoPdf lienzo, DatosDocumentoCompra d, float margen, float ancho, float util)
    {
        var y = margen;
        lienzo.Texto(margen, y, d.EmpresaNombre, true, 16);
        y += 20;
        if (!string.IsNullOrWhiteSpace(d.EmpresaRnc))
        {
            lienzo.Texto(margen, y, $"RNC {d.EmpresaRnc}", false, 9, 0.35f);
            y += 12;
        }

        foreach (var linea in new[] { d.EmpresaDireccion, d.EmpresaTelefono }.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            lienzo.Texto(margen, y, linea!, false, 9, 0.35f);
            y += 12;
        }

        y += 12;
        // Código de barras arriba a la derecha, en la misma fila que el título de la izquierda (sin hueco en blanco).
        var modulos = Codigo128.Modulos(d.Numero);
        var anchoModulo = Math.Min(1.0f, 150f / modulos.Length);
        var anchoBarra = modulos.Length * anchoModulo;
        lienzo.CodigoBarras(ancho - margen - anchoBarra, y, anchoModulo, 20, modulos);
        lienzo.Texto(margen, y + 16, d.Titulo.ToUpperInvariant(), true, 14);

        // Número y fecha debajo del código de barras.
        var yNumero = y + 20 + 13;
        lienzo.TextoDerecha(ancho - margen, yNumero, d.Numero, true, 13);
        lienzo.TextoDerecha(ancho - margen, yNumero + 11, d.Fecha.ToOffset(HoraDominicana.Desfase).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), false, 9, 0.25f);
        y = yNumero + 11 + 6;

        lienzo.Linea(margen, y, margen + util, y, 0.8f);
        y += 14;

        foreach (var fila in d.Encabezado)
        {
            lienzo.Texto(margen, y, fila.Etiqueta, true, 9);
            lienzo.Texto(margen + 90, y, fila.Valor, false, 9);
            y += 14;
        }

        return y + 6;
    }

    private static float TituloTabla(LienzoPdf lienzo, DatosDocumentoCompra d, float margen, float util, float y, float[] bordes)
    {
        lienzo.Rectangulo(margen, y - 2, util, 15, 0.92f);
        lienzo.Texto(margen + 4, y + 9, "Artículo", true, 9);
        lienzo.TextoDerecha(bordes[1], y + 9, "Cantidad", true, 9);
        lienzo.TextoDerecha(bordes[2], y + 9, "Costo", true, 9);
        lienzo.TextoDerecha(bordes[3], y + 9, "Subtotal", true, 9);
        if (d.MostrarItbis)
        {
            lienzo.TextoDerecha(bordes[4], y + 9, "ITBIS", true, 9);
        }

        return y + 16;
    }

    /// <summary>Bordes derechos acumulados: [fin descripción, fin cantidad, fin costo, fin subtotal, (fin itbis)].</summary>
    private static float[] BordesColumnas(float margen, float util, float[] colsNumericas)
    {
        var sumaNumericas = colsNumericas.Sum();
        var bordes = new float[colsNumericas.Length + 1];
        bordes[0] = margen + (util - sumaNumericas); // fin de la columna descripción
        var x = bordes[0];
        for (var i = 0; i < colsNumericas.Length; i++)
        {
            x += colsNumericas[i];
            bordes[i + 1] = x;
        }

        return bordes;
    }

    // ---------------------------------------------------------------- Térmico 80 mm

    private static byte[] Termico(DatosDocumentoCompra d)
    {
        const float ancho = 227f, margen = 10f; // 80 mm ≈ 227 pt
        var util = ancho - 2 * margen;
        var alto = AltoTermico(d, util);
        var lienzo = new LienzoPdf(ancho, alto);
        lienzo.NuevaPagina();
        var y = margen;

        lienzo.TextoCentrado(y, d.EmpresaNombre, true, 10);
        y += 13;
        if (!string.IsNullOrWhiteSpace(d.EmpresaRnc))
        {
            lienzo.TextoCentrado(y, $"RNC {d.EmpresaRnc}", false, 8);
            y += 10;
        }

        y += 4;
        lienzo.TextoCentrado(y, d.Titulo.ToUpperInvariant(), true, 9);
        y += 12;
        lienzo.TextoCentrado(y, d.Numero, true, 9);
        y += 11;
        lienzo.TextoCentrado(y, d.Fecha.ToOffset(HoraDominicana.Desfase).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), false, 8);
        y += 12;

        var modulos = Codigo128.Modulos(d.Numero);
        var anchoModulo = Math.Min(0.9f, util / modulos.Length);
        lienzo.CodigoBarras(margen + (util - modulos.Length * anchoModulo) / 2, y, anchoModulo, 24, modulos);
        y += 28;

        y = LineaPunteada(lienzo, margen, util, y);
        foreach (var fila in d.Encabezado)
        {
            foreach (var linea in Envolver($"{fila.Etiqueta} {fila.Valor}", util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8);
                y += 10;
            }
        }

        y = LineaPunteada(lienzo, margen, util, y);
        foreach (var l in d.Lineas)
        {
            foreach (var linea in Envolver($"{l.Codigo} · {l.Descripcion}", util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8);
                y += 10;
            }

            lienzo.Texto(margen, y, $"{l.Cantidad.ToString("0.####", CultureInfo.InvariantCulture)} x {Monto(l.Costo)}", false, 8);
            lienzo.TextoDerecha(margen + util, y, Monto(l.Subtotal), false, 8);
            y += 11;
        }

        y = LineaPunteada(lienzo, margen, util, y);
        foreach (var t in d.Totales)
        {
            lienzo.Texto(margen, y, t.Etiqueta, t.Fuerte, 8);
            lienzo.TextoDerecha(margen + util, y, Monto(t.Valor), t.Fuerte, 8);
            y += 11;
        }

        foreach (var nota in d.Notas.Where(n => !string.IsNullOrWhiteSpace(n.Texto)))
        {
            y += 3;
            lienzo.Texto(margen, y, nota.Titulo.ToUpperInvariant(), true, 8);
            y += 10;
            foreach (var linea in Envolver(nota.Texto, util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8);
                y += 10;
            }
        }

        y += 4;
        foreach (var linea in Envolver(d.PieLegal, util, 7))
        {
            lienzo.Texto(margen, y, linea, false, 7, 0.4f);
            y += 9;
        }

        return lienzo.Serializar($"{d.Titulo} {d.Numero}");
    }

    private static float AltoTermico(DatosDocumentoCompra d, float util)
    {
        float alto = 10 + 13; // margen + nombre
        if (!string.IsNullOrWhiteSpace(d.EmpresaRnc)) alto += 10;
        alto += 4 + 12 + 11 + 12; // título, número, fecha
        alto += 28 + 8; // barras + punteada
        alto += d.Encabezado.Sum(f => Envolver($"{f.Etiqueta} {f.Valor}", util, 8).Count * 10f);
        alto += 8; // punteada
        alto += d.Lineas.Sum(l => Envolver($"{l.Codigo} · {l.Descripcion}", util, 8).Count * 10f + 11f);
        alto += 8; // punteada
        alto += d.Totales.Count * 11f;
        foreach (var nota in d.Notas.Where(n => !string.IsNullOrWhiteSpace(n.Texto)))
        {
            alto += 3 + 10 + Envolver(nota.Texto, util, 8).Count * 10f;
        }

        alto += 4 + Envolver(d.PieLegal, util, 7).Count * 9f;
        alto += 14; // margen inferior
        return alto;
    }

    // ---------------------------------------------------------------- Texto

    private static string Monto(decimal valor) => valor.ToString("N2", CultureInfo.InvariantCulture);

    private static float LineaPunteada(LienzoPdf lienzo, float margen, float util, float y)
    {
        lienzo.Texto(margen, y, new string('-', Math.Max(1, (int)(util / 3.4f))), false, 8, 0.4f);
        return y + 8;
    }

    internal static List<string> Envolver(string texto, float ancho, float tamano)
    {
        var lineas = new List<string>();
        var palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var actual = new StringBuilder();
        foreach (var palabra in palabras)
        {
            var tentativa = actual.Length == 0 ? palabra : $"{actual} {palabra}";
            if (ExportadorPdf.Medir(tentativa, false, tamano) <= ancho || actual.Length == 0)
            {
                actual.Clear().Append(tentativa);
            }
            else
            {
                lineas.Add(actual.ToString());
                actual.Clear().Append(palabra);
            }
        }

        if (actual.Length > 0)
        {
            lineas.Add(actual.ToString());
        }

        return lineas.Count > 0 ? lineas : [texto];
    }

    private static string Recortar(string texto, float disponible, bool negrita, float tamano)
    {
        if (ExportadorPdf.Medir(texto, negrita, tamano) <= disponible)
        {
            return texto;
        }

        while (texto.Length > 0 && ExportadorPdf.Medir($"{texto}...", negrita, tamano) > disponible)
        {
            texto = texto[..^1];
        }

        return $"{texto}...";
    }
}
