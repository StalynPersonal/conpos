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
/// en el orden exacto del XSD. Los montos de las líneas incluyen ITBIS (IndicadorMontoGravado = 1) y los
/// totales por tasa salen de <see cref="Venta.DesgloseItbis"/>, igual que en el ticket.
/// </summary>
public static class GeneradorEcf
{
    /// <summary>Las facturas de consumo de menos de este monto se informan a la DGII con un resumen (RFCE).</summary>
    public const decimal UmbralResumenConsumo = 250_000m;

    public static bool VaConResumen(Venta venta) =>
        venta.TipoComprobante == TipoComprobanteFiscal.Consumo && venta.Total < UmbralResumenConsumo;

    /// <summary>e-CF sin firmar. <paramref name="fechaFirma"/> se incluye porque es parte de lo firmado.</summary>
    public static string Crear(Venta venta, EmisorFiscal emisor, DateTimeOffset fechaFirma)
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
            hayGravados ? new XElement("IndicadorMontoGravado", 1) : null,
            new XElement("TipoIngresos", "01"),
            new XElement("TipoPago", 1),
            FormasPago(venta));

        var raiz = new XElement("ECF",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                idDoc,
                Emisor(venta, emisor),
                Comprador(venta),
                Totales(desglose, venta.Total)),
            new XElement("DetallesItems", venta.Lineas.OrderBy(l => l.Orden).Select(Item)),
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
                    new XElement("TipoPago", 1),
                    FormasPago(venta)),
                new XElement("Emisor",
                    new XElement("RNCEmisor", FormatoFiscal.SoloDigitos(emisor.Rnc)),
                    new XElement("RazonSocialEmisor", FormatoFiscal.Recortar(emisor.RazonSocial, 150)),
                    new XElement("FechaEmision", FormatoFiscal.Fecha(HoraDominicana.Fecha(venta.Fecha)))),
                Comprador(venta),
                Totales(venta.DesgloseItbis, venta.Total, conTasas: false),
                new XElement("CodigoSeguridadeCF", codigoSeguridad)));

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

    private static XElement Emisor(Venta venta, EmisorFiscal emisor)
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
            new XElement("NumeroFacturaInterna", FormatoFiscal.Recortar(venta.NumeroTexto, 20)),
            new XElement("FechaEmision", FormatoFiscal.Fecha(HoraDominicana.Fecha(venta.Fecha))));
    }

    private static XElement Comprador(Venta venta)
    {
        var tieneNombre = venta.ClienteNombre != ClienteVenta.ConsumidorFinal;
        return new XElement("Comprador",
            venta.ClienteDocumento is { } documento ? new XElement("RNCComprador", documento) : null,
            tieneNombre || venta.ClienteDocumento is not null
                ? new XElement("RazonSocialComprador", FormatoFiscal.Recortar(venta.ClienteNombre, 150))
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

    private static XElement Item(LineaVenta linea)
    {
        // El formato admite 2 decimales en la cantidad. Si la venta usó más (fracciones), se informa la
        // cantidad redondeada y el precio que da el mismo importe.
        var cantidad = decimal.Round(linea.Cantidad, 2, MidpointRounding.AwayFromZero);
        var precio = cantidad == linea.Cantidad || cantidad == 0 ? linea.PrecioUnitario : linea.Importe / cantidad;
        if (cantidad == 0)
        {
            cantidad = 0.01m;
            precio = linea.Importe / cantidad;
        }

        return new XElement("Item",
            new XElement("NumeroLinea", linea.Orden),
            new XElement("TablaCodigosItem",
                new XElement("CodigosItem", new XElement("TipoCodigo", "Interna"), new XElement("CodigoItem", FormatoFiscal.Recortar(linea.Codigo, 35)))),
            new XElement("IndicadorFacturacion", IndicadorFacturacion(linea.TasaItbis)),
            new XElement("NombreItem", FormatoFiscal.Recortar(linea.Descripcion, 80)),
            new XElement("IndicadorBienoServicio", 1),
            new XElement("CantidadItem", FormatoFiscal.Monto(cantidad)),
            new XElement("PrecioUnitarioItem", FormatoFiscal.Precio(precio)),
            linea.Descuento > 0 ? new XElement("DescuentoMonto", FormatoFiscal.Monto(linea.Descuento)) : null,
            linea.Descuento > 0
                ? new XElement("TablaSubDescuento", new XElement("SubDescuento",
                    new XElement("TipoSubDescuento", "$"), new XElement("MontoSubDescuento", FormatoFiscal.Monto(linea.Descuento))))
                : null,
            new XElement("MontoItem", FormatoFiscal.Monto(linea.Total)));
    }
}
