using System.Globalization;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Reportes;

/// <summary>Una factura del suplidor a la que se aplicó el pago.</summary>
public sealed record LineaPagoSuplidor(string Factura, string Origen, DateOnly Vence, decimal MontoFactura, decimal Pagado);

/// <summary>Datos del comprobante de pago a suplidor (documento interno, no fiscal).</summary>
/// <param name="SaldoPendiente">Lo que se le debe todavía al suplidor al momento de imprimir.</param>
public sealed record DatosComprobantePagoSuplidor(
    string EmpresaNombre,
    string? EmpresaRnc,
    string? EmpresaDireccion,
    string? EmpresaTelefono,
    string Numero,
    DateTimeOffset Fecha,
    string Suplidor,
    string? SuplidorDocumento,
    string FormaPago,
    string? Referencia,
    string Usuario,
    IReadOnlyList<LineaPagoSuplidor> Lineas,
    decimal Total,
    decimal SaldoPendiente);

/// <summary>
/// Comprobante de pago a suplidor en PDF (carta 8½×11 o tira térmica de 80 mm): facturas pagadas, saldo pendiente y
/// firmas de quien entrega y quien recibe. No es un comprobante fiscal.
/// </summary>
public static class ComprobantePagoSuplidorPdf
{
    public const string TipoContenido = "application/pdf";
    private const string Titulo = "Comprobante de pago a suplidor";
    private const string Pie = "Comprobante interno de pago. No es un comprobante fiscal.";

    public static byte[] Generar(DatosComprobantePagoSuplidor datos, FormatoComprobante formato) =>
        formato == FormatoComprobante.Termico ? Termico(datos) : Carta(datos);

    private static IEnumerable<(string Etiqueta, string Valor)> Encabezado(DatosComprobantePagoSuplidor d)
    {
        yield return ("Suplidor:", d.Suplidor);
        if (!string.IsNullOrWhiteSpace(d.SuplidorDocumento))
        {
            yield return ("RNC/Céd.:", d.SuplidorDocumento!);
        }

        yield return ("Forma de pago:", d.FormaPago);
        if (!string.IsNullOrWhiteSpace(d.Referencia))
        {
            yield return ("Referencia:", d.Referencia!);
        }

        yield return ("Registrado por:", d.Usuario);
    }

    // ---------------------------------------------------------------- Carta 8½×11

    private static byte[] Carta(DatosComprobantePagoSuplidor d)
    {
        const float ancho = 612f, alto = 792f, margen = 48f;
        var util = ancho - 2 * margen;
        var lienzo = new LienzoPdf(ancho, alto);
        lienzo.NuevaPagina();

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
        var modulos = Codigo128.Modulos(d.Numero);
        var anchoModulo = Math.Min(1.0f, 150f / modulos.Length);
        lienzo.CodigoBarras(ancho - margen - modulos.Length * anchoModulo, y, anchoModulo, 20, modulos);
        lienzo.Texto(margen, y + 16, Titulo.ToUpperInvariant(), true, 14);
        var yNumero = y + 20 + 13;
        lienzo.TextoDerecha(ancho - margen, yNumero, d.Numero, true, 13);
        lienzo.TextoDerecha(ancho - margen, yNumero + 11, Fecha(d.Fecha), false, 9, 0.25f);
        y = yNumero + 11 + 6;
        lienzo.Linea(margen, y, margen + util, y, 0.8f);
        y += 14;

        foreach (var (etiqueta, valor) in Encabezado(d))
        {
            lienzo.Texto(margen, y, etiqueta, true, 9);
            lienzo.Texto(margen + 95, y, valor, false, 9);
            y += 14;
        }

        y += 6;
        // Columnas: Factura | Origen | Vence | Monto factura | Pagado
        float xOrigen = margen + 190, xVence = margen + 290, xMonto = margen + util - 100, xPagado = margen + util;
        y = TituloTabla(lienzo, margen, util, y, xOrigen, xVence, xMonto, xPagado);
        foreach (var l in d.Lineas)
        {
            if (y > alto - margen - 150)
            {
                lienzo.NuevaPagina();
                y = TituloTabla(lienzo, margen, util, margen, xOrigen, xVence, xMonto, xPagado);
            }

            lienzo.Texto(margen + 4, y + 10, l.Factura, false, 9);
            lienzo.Texto(xOrigen, y + 10, l.Origen, false, 9);
            lienzo.Texto(xVence, y + 10, l.Vence.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), false, 9);
            lienzo.TextoDerecha(xMonto, y + 10, Monto(l.MontoFactura), false, 9);
            lienzo.TextoDerecha(xPagado, y + 10, Monto(l.Pagado), false, 9);
            y += 15;
        }

        lienzo.Linea(margen, y, margen + util, y, 0.8f);
        y += 8;
        lienzo.TextoDerecha(margen + util - 110, y + 10, "Total pagado", true, 10);
        lienzo.TextoDerecha(margen + util, y + 10, Monto(d.Total), true, 10);
        y += 15;
        lienzo.TextoDerecha(margen + util - 110, y + 10, "Saldo pendiente con el suplidor", false, 10);
        lienzo.TextoDerecha(margen + util, y + 10, Monto(d.SaldoPendiente), false, 10);
        y += 60;

        // Firmas: quien entrega el pago y quien lo recibe (nombre y cédula).
        var anchoFirma = (util - 40) / 2;
        lienzo.Linea(margen, y, margen + anchoFirma, y, 0.6f);
        lienzo.Linea(margen + anchoFirma + 40, y, margen + util, y, 0.6f);
        lienzo.Texto(margen, y + 12, "Entregado por", false, 9);
        lienzo.Texto(margen + anchoFirma + 40, y + 12, "Recibido por (nombre y firma)", false, 9);
        y += 40;
        lienzo.Linea(margen + anchoFirma + 40, y, margen + util, y, 0.6f);
        lienzo.Texto(margen + anchoFirma + 40, y + 12, "Cédula", false, 9);

        lienzo.Texto(margen, alto - margen + 14, Pie, false, 8, 0.5f);
        return lienzo.Serializar($"{Titulo} {d.Numero}");
    }

    private static float TituloTabla(LienzoPdf lienzo, float margen, float util, float y, float xOrigen, float xVence, float xMonto, float xPagado)
    {
        lienzo.Rectangulo(margen, y - 2, util, 15, 0.92f);
        lienzo.Texto(margen + 4, y + 9, "Factura", true, 9);
        lienzo.Texto(xOrigen, y + 9, "Origen", true, 9);
        lienzo.Texto(xVence, y + 9, "Vence", true, 9);
        lienzo.TextoDerecha(xMonto, y + 9, "Monto factura", true, 9);
        lienzo.TextoDerecha(xPagado, y + 9, "Pagado", true, 9);
        return y + 16;
    }

    // ---------------------------------------------------------------- Térmico 80 mm

    private static byte[] Termico(DatosComprobantePagoSuplidor d)
    {
        const float ancho = 227f, margen = 10f;
        var util = ancho - 2 * margen;
        var encabezado = Encabezado(d).Select(f => $"{f.Etiqueta} {f.Valor}").ToList();
        var alto = 10 + 13 + (string.IsNullOrWhiteSpace(d.EmpresaRnc) ? 0 : 10) + 4 + 12 + 11 + 12 + 28 + 8
                   + encabezado.Sum(t => DocumentoCompraPdf.Envolver(t, util, 8).Count * 10f) + 8
                   + d.Lineas.Count * 21f + 8 + 22 + 90
                   + DocumentoCompraPdf.Envolver(Pie, util, 7).Count * 9f + 14;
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
        lienzo.TextoCentrado(y, "PAGO A SUPLIDOR", true, 9);
        y += 12;
        lienzo.TextoCentrado(y, d.Numero, true, 9);
        y += 11;
        lienzo.TextoCentrado(y, Fecha(d.Fecha), false, 8);
        y += 12;
        var modulos = Codigo128.Modulos(d.Numero);
        var anchoModulo = Math.Min(0.9f, util / modulos.Length);
        lienzo.CodigoBarras(margen + (util - modulos.Length * anchoModulo) / 2, y, anchoModulo, 24, modulos);
        y += 28;

        y = Punteada(lienzo, margen, util, y);
        foreach (var texto in encabezado)
        {
            foreach (var linea in DocumentoCompraPdf.Envolver(texto, util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8);
                y += 10;
            }
        }

        y = Punteada(lienzo, margen, util, y);
        foreach (var l in d.Lineas)
        {
            lienzo.Texto(margen, y, $"{l.Factura} · {l.Origen}", false, 8);
            y += 10;
            lienzo.Texto(margen, y, $"Vence {l.Vence.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} · Fact. {Monto(l.MontoFactura)}", false, 8);
            lienzo.TextoDerecha(margen + util, y, Monto(l.Pagado), false, 8);
            y += 11;
        }

        y = Punteada(lienzo, margen, util, y);
        lienzo.Texto(margen, y, "Total pagado", true, 8);
        lienzo.TextoDerecha(margen + util, y, Monto(d.Total), true, 8);
        y += 11;
        lienzo.Texto(margen, y, "Saldo pendiente", false, 8);
        lienzo.TextoDerecha(margen + util, y, Monto(d.SaldoPendiente), false, 8);
        y += 36;

        foreach (var firma in new[] { "Entregado por", "Recibido por (nombre y firma)", "Cédula" })
        {
            lienzo.Linea(margen + 10, y, margen + util - 10, y, 0.5f);
            lienzo.TextoCentrado(y + 9, firma, false, 7);
            y += 28;
        }

        foreach (var linea in DocumentoCompraPdf.Envolver(Pie, util, 7))
        {
            lienzo.Texto(margen, y, linea, false, 7, 0.4f);
            y += 9;
        }

        return lienzo.Serializar($"{Titulo} {d.Numero}");
    }

    private static string Monto(decimal valor) => valor.ToString("N2", CultureInfo.InvariantCulture);

    private static string Fecha(DateTimeOffset fecha) =>
        fecha.ToOffset(HoraDominicana.Desfase).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private static float Punteada(LienzoPdf lienzo, float margen, float util, float y)
    {
        lienzo.Texto(margen, y, new string('-', Math.Max(1, (int)(util / 3.4f))), false, 8, 0.4f);
        return y + 8;
    }
}
