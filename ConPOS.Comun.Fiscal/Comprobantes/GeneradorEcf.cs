using System.Xml.Linq;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Fiscal.Comprobantes;

/// <summary>Datos del emisor que van en el e-CF.</summary>
public sealed record EmisorFiscal(
    string Rnc,
    string RazonSocial,
    string? NombreComercial,
    string? Sucursal,
    string Direccion,
    string? Telefono,
    string? Correo);

/// <summary>
/// Arma el XML del e-CF (formato DGII v1.0) de una venta de la caja: E31, E32 y E45. Los elementos van
/// en el orden exacto del XSD. Según la empresa, los montos de las líneas incluyen ITBIS
/// (IndicadorMontoGravado = 1) o van sin ITBIS (= 0, como la factura DGII estándar); los totales por tasa
/// salen de <see cref="Venta.DesgloseItbis"/>, igual que en el ticket.
/// </summary>
public static partial class GeneradorEcf
{
    /// <summary>Las facturas de consumo de menos de este monto se informan a la DGII con un resumen (RFCE).</summary>
    public const decimal UmbralResumenConsumo = 250_000m;

    public static bool VaConResumen(Venta venta) =>
        venta.TipoComprobante == TipoComprobanteFiscal.Consumo && venta.Total < UmbralResumenConsumo;

    /// <summary>
    /// e-CF sin firmar. <paramref name="fechaFirma"/> se incluye porque es parte de lo firmado.
    /// Con <paramref name="precioIncluyeItbis"/> en falso, los ítems van sin ITBIS (IndicadorMontoGravado = 0),
    /// como la factura de crédito fiscal de la DGII; los totales no cambian.
    /// </summary>
    public static string Crear(Venta venta, EmisorFiscal emisor, DateTimeOffset fechaFirma, bool precioIncluyeItbis = true)
    {
        if (venta.ENcf is null)
        {
            throw new InvalidOperationException("La venta no tiene e-NCF.");
        }

        var tipo = venta.TipoComprobante;
        var desglose = venta.DesgloseItbis;
        var hayGravados = desglose.Any(d => d.Tasa != TasaItbis.Exento && d.Total > 0);

        var idDoc = new XElement("IdDoc",
            new XElement("TipoeCF", (int)tipo),
            new XElement("eNCF", venta.ENcf),
            TiposComprobante.LlevaVencimiento(tipo) && venta.ENcfVence is { } vence ? new XElement("FechaVencimientoSecuencia", FormatoFiscal.Fecha(vence)) : null,
            hayGravados ? new XElement("IndicadorMontoGravado", precioIncluyeItbis ? 1 : 0) : null,
            new XElement("TipoIngresos", "01"),
            new XElement("TipoPago", venta.EsCredito ? 2 : 1),
            venta.EsCredito && venta.FechaLimitePago is { } limite ? new XElement("FechaLimitePago", FormatoFiscal.Fecha(limite)) : null,
            FormasPago(venta));

        var raiz = new XElement("ECF",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                idDoc,
                Emisor(venta.NumeroTexto, venta.Fecha, emisor),
                Comprador(venta.ClienteNombre, venta.ClienteDocumento),
                Totales(desglose, venta.Total)),
            new XElement("DetallesItems", venta.Lineas.OrderBy(l => l.Orden).Select(l =>
                Item(l.Orden, l.Codigo, l.Descripcion, l.TasaItbis, l.Cantidad, l.PrecioUnitario, l.Importe, l.Descuento, l.Total, precioIncluyeItbis, SubDescuentos(l), l.EsServicio))),
            new XElement("FechaHoraFirma", FormatoFiscal.FechaHora(fechaFirma)));

        return raiz.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>
    /// Resumen de factura de consumo (RFCE) para las E32 de menos de RD$250,000. Lleva el código de
    /// seguridad del e-CF completo, que la caja conserva.
    /// </summary>
    public static string CrearResumen(Venta venta, EmisorFiscal emisor, string codigoSeguridad)
    {
        var raiz = new XElement("RFCE",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                new XElement("IdDoc",
                    new XElement("TipoeCF", 32),
                    new XElement("eNCF", venta.ENcf),
                    new XElement("TipoIngresos", "01"),
                    new XElement("TipoPago", venta.EsCredito ? 2 : 1),
                    FormasPago(venta)),
                new XElement("Emisor",
                    new XElement("RNCEmisor", FormatoFiscal.SoloDigitos(emisor.Rnc)),
                    new XElement("RazonSocialEmisor", FormatoFiscal.Recortar(emisor.RazonSocial, 150)),
                    new XElement("FechaEmision", FormatoFiscal.Fecha(HoraDominicana.Fecha(venta.Fecha)))),
                Comprador(venta.ClienteNombre, venta.ClienteDocumento),
                Totales(venta.DesgloseItbis, venta.Total, conTasas: false),
                new XElement("CodigoSeguridadeCF", codigoSeguridad)));

        return raiz.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>
    /// Nota de crédito (E34) de una devolución: referencia el e-NCF de la venta (InformacionReferencia),
    /// indica si se emite a más de 30 días y el código de modificación (1 anula, 3 corrige montos).
    /// </summary>
    public static string CrearNotaCredito(Devolucion devolucion, EmisorFiscal emisor, DateTimeOffset fechaFirma, bool precioIncluyeItbis = true)
    {
        if (devolucion.ENcf is null)
        {
            throw new InvalidOperationException("La devolución no tiene e-NCF.");
        }

        var desglose = devolucion.DesgloseItbis;
        var hayGravados = desglose.Any(d => d.Tasa != TasaItbis.Exento && d.Total > 0);
        var comprador = devolucion.ClienteDocumento is null ? null : Comprador(devolucion.ClienteNombre, devolucion.ClienteDocumento);

        var raiz = new XElement("ECF",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                new XElement("IdDoc",
                    new XElement("TipoeCF", 34),
                    new XElement("eNCF", devolucion.ENcf),
                    new XElement("IndicadorNotaCredito", devolucion.MasDe30Dias ? 1 : 0),
                    hayGravados ? new XElement("IndicadorMontoGravado", precioIncluyeItbis ? 1 : 0) : null,
                    new XElement("TipoIngresos", "01"),
                    new XElement("TipoPago", 1)),
                Emisor(devolucion.NumeroTexto, devolucion.Fecha, emisor),
                comprador,
                Totales(desglose, devolucion.Total)),
            new XElement("DetallesItems", devolucion.Lineas.OrderBy(l => l.Orden).Select(l =>
                Item(l.Orden, l.Codigo, l.Descripcion, l.TasaItbis, l.Cantidad, l.PrecioUnitario, l.Importe, l.Descuento, l.Total, precioIncluyeItbis, esServicio: l.EsServicio))),
            new XElement("InformacionReferencia",
                new XElement("NCFModificado", devolucion.ENcfOriginal),
                new XElement("FechaNCFModificado", FormatoFiscal.Fecha(HoraDominicana.Fecha(devolucion.FechaVenta))),
                new XElement("CodigoModificacion", devolucion.CodigoModificacion),
                new XElement("RazonModificacion", FormatoFiscal.Recortar(devolucion.Motivo, 90))),
            new XElement("FechaHoraFirma", FormatoFiscal.FechaHora(fechaFirma)));

        return raiz.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Código del indicador de facturación de la DGII para la tasa de ITBIS.</summary>
    public static int IndicadorFacturacion(TasaItbis tasa) => tasa switch
    {
        TasaItbis.General => 1,
        TasaItbis.Reducida => 2,
        TasaItbis.Exento => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(tasa)),
    };

    internal static XElement Emisor(string numeroInterno, DateTimeOffset fecha, EmisorFiscal emisor)
    {
        var telefono = emisor.Telefono?.Trim();
        var telefonoValido = telefono is { Length: 12 } && System.Text.RegularExpressions.Regex.IsMatch(telefono, @"^\d{3}-\d{3}-\d{4}$");
        var correoValido = emisor.Correo is { Length: > 0 } c && System.Text.RegularExpressions.Regex.IsMatch(c, @"^\w+([-+.]\w+)*@\w+([-.]\w+)*\.\w+([-.]\w+)*$");

        return new XElement("Emisor",
            new XElement("RNCEmisor", FormatoFiscal.SoloDigitos(emisor.Rnc)),
            new XElement("RazonSocialEmisor", FormatoFiscal.Recortar(emisor.RazonSocial, 150)),
            string.IsNullOrWhiteSpace(emisor.NombreComercial) ? null : new XElement("NombreComercial", FormatoFiscal.Recortar(emisor.NombreComercial, 150)),
            string.IsNullOrWhiteSpace(emisor.Sucursal) ? null : new XElement("Sucursal", FormatoFiscal.Recortar(emisor.Sucursal, 20)),
            new XElement("DireccionEmisor", FormatoFiscal.Recortar(string.IsNullOrWhiteSpace(emisor.Direccion) ? "N/A" : emisor.Direccion, 100)),
            telefonoValido ? new XElement("TablaTelefonoEmisor", new XElement("TelefonoEmisor", telefono)) : null,
            correoValido ? new XElement("CorreoEmisor", FormatoFiscal.Recortar(emisor.Correo, 80)) : null,
            new XElement("NumeroFacturaInterna", FormatoFiscal.Recortar(numeroInterno, 20)),
            new XElement("FechaEmision", FormatoFiscal.Fecha(HoraDominicana.Fecha(fecha))));
    }

    private static XElement Comprador(string nombre, string? documento)
    {
        var tieneNombre = nombre != ClienteVenta.ConsumidorFinal;
        return new XElement("Comprador",
            documento is not null ? new XElement("RNCComprador", documento) : null,
            tieneNombre || documento is not null
                ? new XElement("RazonSocialComprador", FormatoFiscal.Recortar(nombre, 150))
                : null);
    }

    private static XElement? FormasPago(Venta venta)
    {
        // El efectivo se informa neto del cambio devuelto: la suma de las formas da el total.
        var formas = venta.Pagos
            .GroupBy(p => CodigoFormaPago(p.Metodo))
            .Select(g => (Forma: g.Key, Monto: g.Sum(p => p.Monto) - (g.Key == 1 ? venta.Cambio : 0)))
            .Where(f => f.Monto > 0)
            .OrderBy(f => f.Forma)
            .Take(7)
            .ToList();

        return formas.Count == 0
            ? null
            : new XElement("TablaFormasPago", formas.Select(f =>
                new XElement("FormaDePago", new XElement("FormaPago", f.Forma), new XElement("MontoPago", FormatoFiscal.Monto(f.Monto)))));
    }

    private static int CodigoFormaPago(MetodoPago metodo) => metodo switch
    {
        MetodoPago.Efectivo => 1,
        MetodoPago.Cheque or MetodoPago.Transferencia => 2,
        MetodoPago.Tarjeta => 3,
        MetodoPago.Credito => 4,
        MetodoPago.NotaCredito => 7,
        // Puntos de fidelidad: "otras formas de pago"; no es 5 (bonos o certificados de regalo, Norma 03-2008): los puntos no se venden y el 5 solo admite E32.
        MetodoPago.Puntos => 8,
        _ => 8,
    };

    /// <param name="conTasas">El RFCE no lleva los porcentajes ITBIS1/ITBIS2.</param>
    private static XElement Totales(IReadOnlyList<DesgloseTasa> desglose, decimal total, bool conTasas = true)
    {
        var general = desglose.FirstOrDefault(d => d.Tasa == TasaItbis.General && d.Total > 0);
        var reducida = desglose.FirstOrDefault(d => d.Tasa == TasaItbis.Reducida && d.Total > 0);
        var exento = desglose.FirstOrDefault(d => d.Tasa == TasaItbis.Exento && d.Total > 0);
        var hayGravados = general is not null || reducida is not null;

        return new XElement("Totales",
            hayGravados ? new XElement("MontoGravadoTotal", FormatoFiscal.Monto((general?.BaseImponible ?? 0) + (reducida?.BaseImponible ?? 0))) : null,
            general is null ? null : new XElement("MontoGravadoI1", FormatoFiscal.Monto(general.BaseImponible)),
            reducida is null ? null : new XElement("MontoGravadoI2", FormatoFiscal.Monto(reducida.BaseImponible)),
            exento is null ? null : new XElement("MontoExento", FormatoFiscal.Monto(exento.Total)),
            general is null || !conTasas ? null : new XElement("ITBIS1", 18),
            reducida is null || !conTasas ? null : new XElement("ITBIS2", 16),
            hayGravados ? new XElement("TotalITBIS", FormatoFiscal.Monto((general?.Itbis ?? 0) + (reducida?.Itbis ?? 0))) : null,
            general is null ? null : new XElement("TotalITBIS1", FormatoFiscal.Monto(general.Itbis)),
            reducida is null ? null : new XElement("TotalITBIS2", FormatoFiscal.Monto(reducida.Itbis)),
            new XElement("MontoTotal", FormatoFiscal.Monto(total)));
    }

    /// <summary>Un subdescuento del ítem: en pesos ($) o en porcentaje (%), siempre con su monto.</summary>
    private sealed record SubDescuento(string Tipo, decimal? Porcentaje, decimal Monto);

    /// <summary>
    /// Fase 15: el descuento de la línea se informa por partes. La oferta (promoción de línea) y la parte de la promoción por
    /// monto de factura van en pesos; el descuento manual va como porcentaje. La suma es el DescuentoMonto del ítem.
    /// </summary>
    private static IReadOnlyList<SubDescuento> SubDescuentos(LineaVenta l)
    {
        var partes = new List<SubDescuento>();
        if (l.DescuentoPromocion > 0)
        {
            partes.Add(new SubDescuento("$", null, l.DescuentoPromocion));
        }

        if (l.DescuentoManual > 0)
        {
            var porcentaje = decimal.Round(l.DescuentoPorcentaje, 2, MidpointRounding.AwayFromZero);
            partes.Add(new SubDescuento("%", porcentaje > 0 ? porcentaje : null, l.DescuentoManual));
        }

        if (l.DescuentoFactura > 0)
        {
            partes.Add(new SubDescuento("$", null, l.DescuentoFactura));
        }

        return partes.Sum(p => p.Monto) == l.Descuento ? partes : [new SubDescuento("$", null, l.Descuento)];
    }

    private static XElement Item(
        int orden, string codigo, string descripcion, TasaItbis tasa, decimal cantidadOriginal, decimal precioUnitario, decimal importe,
        decimal descuento, decimal total, bool incluyeItbis, IReadOnlyList<SubDescuento>? subdescuentos = null, bool esServicio = false)
    {
        subdescuentos ??= [new SubDescuento("$", null, descuento)];

        // En modo "por fuera" (IndicadorMontoGravado = 0) los montos del ítem van sin ITBIS: el precio, el
        // importe, el descuento y el monto del ítem se desglosan a su base imponible (el ITBIS solo va en Totales).
        decimal SinItbis(decimal monto) => incluyeItbis ? monto : Itbis.Desglosar(monto, tasa).BaseImponible;

        // El formato admite 2 decimales en la cantidad. Si se usó más (fracciones), se informa la cantidad
        // redondeada y el precio que da el mismo importe.
        var cantidad = decimal.Round(cantidadOriginal, 2, MidpointRounding.AwayFromZero);
        if (cantidad == 0)
        {
            cantidad = 0.01m;
        }

        var importeItem = SinItbis(importe);
        var montoItem = SinItbis(total);

        // Por fuera, precio, descuento y monto salen del importe y del total ya desglosados, para que siempre se cumpla
        // precio × cantidad − descuento = monto del ítem (la DGII lo valida). Desglosarlos por separado descuadraba centavos.
        var precio = incluyeItbis && cantidad == cantidadOriginal ? precioUnitario : importeItem / cantidad;
        var descuentoItem = incluyeItbis ? descuento : importeItem - montoItem;
        var partes = subdescuentos.Where(s => s.Monto > 0).ToList();
        var montosPartes = partes.Select(s => SinItbis(s.Monto)).ToList();
        if (montosPartes.Count > 0)
        {
            // El último subdescuento absorbe el residuo del redondeo: la suma da exactamente el descuento del ítem.
            montosPartes[^1] = descuentoItem - montosPartes.Take(montosPartes.Count - 1).Sum();
        }

        return new XElement("Item",
            new XElement("NumeroLinea", orden),
            new XElement("TablaCodigosItem",
                new XElement("CodigosItem", new XElement("TipoCodigo", "Interna"), new XElement("CodigoItem", FormatoFiscal.Recortar(codigo, 35)))),
            new XElement("IndicadorFacturacion", IndicadorFacturacion(tasa)),
            new XElement("NombreItem", FormatoFiscal.Recortar(descripcion, 80)),
            new XElement("IndicadorBienoServicio", esServicio ? 2 : 1),
            new XElement("CantidadItem", FormatoFiscal.Monto(cantidad)),
            new XElement("PrecioUnitarioItem", FormatoFiscal.Precio(precio)),
            descuento > 0 ? new XElement("DescuentoMonto", FormatoFiscal.Monto(descuentoItem)) : null,
            descuento > 0
                ? new XElement("TablaSubDescuento", partes.Select((s, i) => new XElement("SubDescuento",
                    new XElement("TipoSubDescuento", s.Tipo),
                    s.Porcentaje is { } porcentaje ? new XElement("SubDescuentoPorcentaje", FormatoFiscal.Monto(porcentaje)) : null,
                    new XElement("MontoSubDescuento", FormatoFiscal.Monto(montosPartes[i])))))
                : null,
            new XElement("MontoItem", FormatoFiscal.Monto(montoItem)));
    }
}
