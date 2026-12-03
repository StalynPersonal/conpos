using System.Globalization;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Reportes;

/// <summary>Una forma de pago del cuadre: lo esperado, lo que declaró el cajero, lo contado y la diferencia.</summary>
public sealed record LineaCuadreMetodo(string Metodo, decimal Esperado, decimal Declarado, decimal Contado, decimal Diferencia);

/// <summary>Una denominación contada en el cierre (billete o moneda × cantidad).</summary>
public sealed record LineaCuadreDenominacion(decimal Valor, int Cantidad);

/// <summary>Datos de un cuadre de caja ya conciliado para su representación impresa (carta, para firmar y archivar).</summary>
public sealed record DatosCuadreCaja(
    string EmpresaNombre,
    string? EmpresaRnc,
    string? EmpresaDireccion,
    string? EmpresaTelefono,
    long NumeroTurno,
    int NumeroCaja,
    string Sucursal,
    string Cajero,
    DateTimeOffset Apertura,
    DateTimeOffset? Cierre,
    string? CuadradoPor,
    DateTimeOffset? CuadradoEn,
    string? MotivoDiferencia,
    IReadOnlyList<LineaCuadreMetodo> Metodos,
    IReadOnlyList<LineaCuadreDenominacion> Denominaciones);

/// <summary>
/// Cuadre de caja en PDF (hoja carta 8½×11, sin librerías de terceros), con el conteo por forma de pago,
/// el desglose de denominaciones y un bloque de firmas para archivar el turno conciliado.
/// </summary>
public static class CuadreCajaPdf
{
    public const string TipoContenido = "application/pdf";

    public static byte[] Generar(DatosCuadreCaja d)
    {
        const float ancho = 612f, alto = 792f, margen = 48f;
        var lienzo = new LienzoPdf(ancho, alto);
        lienzo.NuevaPagina();
        var util = ancho - 2 * margen;
        var y = margen;

        // Encabezado de la empresa.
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

        // Título y número de turno.
        y += 10;
        lienzo.Texto(margen, y, "CUADRE DE CAJA", true, 14);
        lienzo.TextoDerecha(ancho - margen, y, $"Turno #{d.NumeroTurno}", true, 12);
        y += 18;

        lienzo.Texto(margen, y, $"Caja {d.NumeroCaja} · {d.Sucursal}", false, 10, 0.25f);
        lienzo.TextoDerecha(ancho - margen, y, $"Cajero: {d.Cajero}", false, 10, 0.25f);
        y += 14;

        lienzo.Texto(margen, y, $"Apertura: {Fecha(d.Apertura)}", false, 9, 0.35f);
        lienzo.TextoDerecha(ancho - margen, y, $"Cierre: {(d.Cierre is { } c ? Fecha(c) : "—")}", false, 9, 0.35f);
        y += 16;

        lienzo.Linea(margen, y, ancho - margen, y, 0.8f);
        y += 14;

        if (!string.IsNullOrWhiteSpace(d.CuadradoPor))
        {
            lienzo.Texto(margen, y, $"Cuadrado por {d.CuadradoPor}{(d.CuadradoEn is { } e ? $" el {Fecha(e)}" : "")}.", false, 9, 0.25f);
            y += 16;
        }

        // Tabla por forma de pago.
        var xEsperado = margen + 250f;
        var xDeclarado = margen + 350f;
        var xContado = margen + 445f;
        var xDiferencia = margen + util;

        lienzo.Rectangulo(margen, y - 2, util, 15, 0.92f);
        lienzo.Texto(margen + 4, y + 9, "Forma de pago", true, 9);
        lienzo.TextoDerecha(xEsperado, y + 9, "Esperado", true, 9);
        lienzo.TextoDerecha(xDeclarado, y + 9, "Declaró cajero", true, 9);
        lienzo.TextoDerecha(xContado, y + 9, "Contado", true, 9);
        lienzo.TextoDerecha(xDiferencia, y + 9, "Diferencia", true, 9);
        y += 16;

        decimal totEsperado = 0, totDeclarado = 0, totContado = 0, totDiferencia = 0;
        foreach (var m in d.Metodos)
        {
            lienzo.Texto(margen + 4, y + 9, m.Metodo, false, 9);
            lienzo.TextoDerecha(xEsperado, y + 9, Monto(m.Esperado), false, 9);
            lienzo.TextoDerecha(xDeclarado, y + 9, Monto(m.Declarado), false, 9);
            lienzo.TextoDerecha(xContado, y + 9, Monto(m.Contado), false, 9);
            lienzo.TextoDerecha(xDiferencia, y + 9, Monto(m.Diferencia), m.Diferencia != 0, 9);
            y += 14;
            totEsperado += m.Esperado;
            totDeclarado += m.Declarado;
            totContado += m.Contado;
            totDiferencia += m.Diferencia;
        }

        lienzo.Linea(margen, y, margen + util, y, 0.5f);
        y += 4;
        lienzo.Texto(margen + 4, y + 9, "Total", true, 9);
        lienzo.TextoDerecha(xEsperado, y + 9, Monto(totEsperado), true, 9);
        lienzo.TextoDerecha(xDeclarado, y + 9, Monto(totDeclarado), true, 9);
        lienzo.TextoDerecha(xContado, y + 9, Monto(totContado), true, 9);
        lienzo.TextoDerecha(xDiferencia, y + 9, Monto(totDiferencia), true, 9);
        y += 20;

        // Desglose de denominaciones del efectivo (si se registró).
        if (d.Denominaciones.Count > 0)
        {
            lienzo.Texto(margen, y, "Desglose del efectivo contado", true, 10);
            y += 15;

            var xCantidad = margen + 200f;
            var xSubtotal = margen + 340f;
            lienzo.Rectangulo(margen, y - 2, 340f, 15, 0.92f);
            lienzo.Texto(margen + 4, y + 9, "Denominación", true, 9);
            lienzo.TextoDerecha(xCantidad, y + 9, "Cantidad", true, 9);
            lienzo.TextoDerecha(xSubtotal, y + 9, "Subtotal", true, 9);
            y += 16;

            decimal totalEfectivo = 0;
            foreach (var den in d.Denominaciones)
            {
                var subtotal = den.Valor * den.Cantidad;
                lienzo.Texto(margen + 4, y + 9, Monto(den.Valor), false, 9);
                lienzo.TextoDerecha(xCantidad, y + 9, den.Cantidad.ToString(CultureInfo.InvariantCulture), false, 9);
                lienzo.TextoDerecha(xSubtotal, y + 9, Monto(subtotal), false, 9);
                y += 14;
                totalEfectivo += subtotal;
            }

            lienzo.Linea(margen, y, margen + 340f, y, 0.5f);
            y += 4;
            lienzo.Texto(margen + 4, y + 9, "Total efectivo", true, 9);
            lienzo.TextoDerecha(xSubtotal, y + 9, Monto(totalEfectivo), true, 9);
            y += 20;
        }

        // Motivo de la diferencia (si lo hubo).
        if (!string.IsNullOrWhiteSpace(d.MotivoDiferencia))
        {
            lienzo.Texto(margen, y, "Motivo de la diferencia", true, 10);
            y += 14;
            foreach (var linea in Envolver(d.MotivoDiferencia!, util, 9))
            {
                lienzo.Texto(margen, y, linea, false, 9);
                y += 12;
            }
        }

        // Bloque de firmas, anclado hacia el pie.
        var yFirmas = Math.Max(y + 40, alto - margen - 70);
        var mitad = (util - 30) / 2;
        Firma(lienzo, margen, yFirmas, mitad, "Cuadrado por", d.CuadradoPor ?? "");
        Firma(lienzo, margen + mitad + 30, yFirmas, mitad, "Revisado conforme", "");

        lienzo.Texto(margen, alto - margen + 14, $"ConPOS · {d.EmpresaNombre}", false, 8, 0.5f);
        return lienzo.Serializar($"Cuadre turno #{d.NumeroTurno} - Caja {d.NumeroCaja}");
    }

    private static void Firma(LienzoPdf lienzo, float x, float y, float ancho, string etiqueta, string nombre)
    {
        lienzo.Linea(x, y, x + ancho, y, 0.8f);
        lienzo.Texto(x, y + 12, etiqueta, true, 9);
        if (!string.IsNullOrWhiteSpace(nombre))
        {
            lienzo.Texto(x, y + 24, nombre, false, 9);
        }
    }

    private static string Fecha(DateTimeOffset f) =>
        f.ToOffset(HoraDominicana.Desfase).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string Monto(decimal valor) => valor.ToString("N2", CultureInfo.InvariantCulture);

    /// <summary>Parte un texto largo en líneas que caben en el ancho dado.</summary>
    private static IEnumerable<string> Envolver(string texto, float ancho, float tamano)
    {
        var palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var linea = "";
        foreach (var palabra in palabras)
        {
            var tentativa = linea.Length == 0 ? palabra : $"{linea} {palabra}";
            if (ExportadorPdf.Medir(tentativa, false, tamano) > ancho && linea.Length > 0)
            {
                yield return linea;
                linea = palabra;
            }
            else
            {
                linea = tentativa;
            }
        }

        if (linea.Length > 0)
        {
            yield return linea;
        }
    }
}
