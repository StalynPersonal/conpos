using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Fiscal.Comprobantes;
using ConPOS.Comun.Fiscal.Dgii;
using ConPOS.Comun.Fiscal.Esquemas;
using ConPOS.Comun.Fiscal.Firma;

namespace ConPOS.Pruebas.Dominio;

/// <summary>e-CF contra los XSD oficiales de la DGII, firmados con un certificado autofirmado de prueba.</summary>
public sealed class ComprobantesFiscalesTests
{
    private static readonly EmisorFiscal Emisor = new("101-00000-1", "Ferretería El Constructor SRL", "El Constructor", "Centro",
        "Av. Duarte 123, Santo Domingo", "809-555-0000", "ventas@elconstructor.do");

    private static readonly DateOnly Vence = new(2027, 12, 31);
    private static readonly DateTimeOffset Ahora = new(2026, 11, 20, 15, 30, 0, TimeSpan.Zero);

    internal static X509Certificate2 CertificadoPrueba()
    {
        using var rsa = RSA.Create(2048);
        var solicitud = new CertificateRequest("CN=ConPOS Pruebas, O=Ferreteria de Pruebas", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return solicitud.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    private static DatosLineaVenta Linea(string codigo, decimal cantidad, decimal precio, TasaItbis tasa, decimal descuento = 0) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), codigo, $"Artículo {codigo}", Guid.CreateVersion7(), "UND", cantidad, cantidad,
            precio, Montos.Redondear(precio * cantidad), descuento, tasa, null, null);

    private static Venta Venta(TipoComprobanteFiscal tipo, ClienteVenta cliente, long secuencia, params DatosLineaVenta[] lineas)
    {
        var total = lineas.Sum(l => l.Importe - Montos.Redondear(l.Importe * l.DescuentoPorcentaje / 100m));
        var venta = ConPOS.Comun.Dominio.Ventas.Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 45, Ahora,
            Guid.CreateVersion7(), "cajero", cliente, tipo, lineas,
            [new DatosPago(MetodoPago.Tarjeta, Math.Min(100m, total), "APR-1"), new DatosPago(MetodoPago.Efectivo, total, null)]);
        venta.AsignarENcf(NumeroENcf.Formatear(tipo, secuencia), Vence);
        return venta;
    }

    [Fact]
    public void Factura_de_consumo_firmada_cumple_el_xsd_y_lleva_su_resumen()
    {
        using var certificado = CertificadoPrueba();
        var venta = Venta(TipoComprobanteFiscal.Consumo, ClienteVenta.Consumidor, 1,
            Linea("CLV-3", 60, 8.5m, TasaItbis.General),
            Linea("CAB-12N", 2.5m, 38m, TasaItbis.General, descuento: 10),
            Linea("MAN-01", 1, 250m, TasaItbis.Exento));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF32"));
        Assert.True(FirmadorXml.Verificar(emitido.Xml, out _));
        Assert.Equal(FirmadorXml.LeerValorFirma(emitido.Xml)![..6], emitido.CodigoSeguridad);

        var ecf = XElement.Parse(emitido.Xml);
        var totales = ecf.Element("Encabezado")!.Element("Totales")!;
        Assert.Equal(venta.Total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), totales.Element("MontoTotal")!.Value);
        Assert.Equal(venta.Itbis.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), totales.Element("TotalITBIS")!.Value);
        Assert.Equal("250.00", totales.Element("MontoExento")!.Value);
        Assert.Null(ecf.Element("Encabezado")!.Element("IdDoc")!.Element("FechaVencimientoSecuencia"));   // E32 no lo lleva
        Assert.Equal("20-11-2026 11:30:00", ecf.Element("FechaHoraFirma")!.Value);                        // hora de RD

        // Base + ITBIS de cada tasa = suma de los ítems (sin descuadre de centavos).
        var montos = ecf.Element("DetallesItems")!.Elements("Item").Sum(i => decimal.Parse(i.Element("MontoItem")!.Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(venta.Total, montos);

        Assert.True(emitido.EsResumen);
        Assert.Empty(ValidadorEsquemas.Validar(emitido.XmlResumen!, ValidadorEsquemas.Rfce));
        Assert.True(FirmadorXml.Verificar(emitido.XmlResumen!, out _));
        Assert.Contains($"<CodigoSeguridadeCF>{emitido.CodigoSeguridad}</CodigoSeguridadeCF>", emitido.XmlResumen);
    }

    [Fact]
    public void El_regimen_especial_e44_es_exento_y_cumple_su_xsd()
    {
        var invariante = System.Globalization.CultureInfo.InvariantCulture;
        using var certificado = CertificadoPrueba();
        // Producto a 118.00 con ITBIS incluido (18%) = 100.00 de base. Al ser E44 (exento) se cobra la base.
        var venta = Venta(TipoComprobanteFiscal.RegimenesEspeciales, new ClienteVenta("Zona Franca Las Américas", "131-92205-8"), 3,
            Linea("CLV-3", 6, 118m, TasaItbis.General),
            Linea("MAN-01", 1, 250m, TasaItbis.Exento));

        // Se cobra la base (sin ITBIS): 6 x 100 + 250 = 850.00, sin ITBIS.
        Assert.Equal(850m, venta.Total);
        Assert.Equal(0m, venta.Itbis);
        Assert.Equal(850m, venta.Subtotal);
        Assert.All(venta.Lineas, l => Assert.Equal(TasaItbis.Exento, l.TasaItbis));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, ValidadorEsquemas.EsquemaEcf((int)TipoComprobanteFiscal.RegimenesEspeciales)));
        var encabezado = XElement.Parse(emitido.Xml).Element("Encabezado")!;
        Assert.Null(encabezado.Element("IdDoc")!.Element("IndicadorMontoGravado"));   // exento: no hay monto gravado
        var totales = encabezado.Element("Totales")!;
        Assert.Null(totales.Element("MontoGravadoTotal"));
        Assert.Null(totales.Element("TotalITBIS"));
        Assert.Equal("850.00", totales.Element("MontoExento")!.Value);
        Assert.Equal("850.00", totales.Element("MontoTotal")!.Value);
    }

    [Theory]
    [InlineData(TipoComprobanteFiscal.CreditoFiscal)]
    [InlineData(TipoComprobanteFiscal.Gubernamental)]
    public void Credito_fiscal_y_gubernamental_cumplen_su_xsd(TipoComprobanteFiscal tipo)
    {
        using var certificado = CertificadoPrueba();
        var venta = Venta(tipo, new ClienteVenta("Constructora Díaz SRL", "131-92205-8"), 7,
            Linea("CEM-425", 10, 520m, TasaItbis.General),
            Linea("PIN-01", 3, 116m, TasaItbis.Reducida));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, ValidadorEsquemas.EsquemaEcf((int)tipo)));
        Assert.False(emitido.EsResumen);
        Assert.Null(emitido.XmlResumen);
        var idDoc = XElement.Parse(emitido.Xml).Element("Encabezado")!.Element("IdDoc")!;
        Assert.Equal("31-12-2027", idDoc.Element("FechaVencimientoSecuencia")!.Value);

        var leido = EmisionComprobante.Leer(emitido.Xml);
        Assert.Equal(("131922058", "101000001", venta.Total), (leido.RncComprador, leido.RncEmisor, leido.MontoTotal));
    }

    [Fact]
    public void En_modo_por_fuera_los_items_van_sin_itbis_con_indicador_cero()
    {
        var invariante = System.Globalization.CultureInfo.InvariantCulture;
        using var certificado = CertificadoPrueba();
        // 118 con ITBIS = 100 de base + 18% de ITBIS.
        var venta = Venta(TipoComprobanteFiscal.CreditoFiscal, new ClienteVenta("Constructora Díaz SRL", "131-92205-8"), 8,
            Linea("CLV-3", 6, 118m, TasaItbis.General));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora, precioIncluyeItbis: false);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, ValidadorEsquemas.EsquemaEcf((int)TipoComprobanteFiscal.CreditoFiscal)));
        var ecf = XElement.Parse(emitido.Xml);
        Assert.Equal("0", ecf.Element("Encabezado")!.Element("IdDoc")!.Element("IndicadorMontoGravado")!.Value);

        var item = ecf.Element("DetallesItems")!.Element("Item")!;
        Assert.Equal(100m, decimal.Parse(item.Element("PrecioUnitarioItem")!.Value, invariante)); // 118 / 1.18
        Assert.Equal(600m, decimal.Parse(item.Element("MontoItem")!.Value, invariante));          // 6 × 100 base

        // Los totales no cambian: la base y el ITBIS siguen igual y el gran total es con ITBIS.
        var totales = ecf.Element("Encabezado")!.Element("Totales")!;
        Assert.Equal(600m, decimal.Parse(totales.Element("MontoGravadoTotal")!.Value, invariante));
        Assert.Equal(108m, decimal.Parse(totales.Element("TotalITBIS")!.Value, invariante));
        Assert.Equal(venta.Total, decimal.Parse(totales.Element("MontoTotal")!.Value, invariante)); // 708.00
    }

    [Fact]
    public void Por_fuera_el_precio_por_la_cantidad_menos_el_descuento_da_el_monto_del_item()
    {
        using var certificado = CertificadoPrueba();
        var invariante = System.Globalization.CultureInfo.InvariantCulture;
        // 7 arandelas a 0.85 base (importe 5.95 + 18% = 7.02; el unitario con ITBIS se muestra 1.00) y 8% de descuento:
        // antes salía precio 0.85 × 7 − 0.47 = 5.48 contra un monto del ítem de 5.47.
        var linea = Linea("ARA-1", 7, 1.00m, TasaItbis.General, descuento: 8) with { Importe = 7.02m };
        var venta = Venta(TipoComprobanteFiscal.CreditoFiscal, new ClienteVenta("Constructora Díaz SRL", "131-92205-8"), 9, linea);

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora, precioIncluyeItbis: false);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, ValidadorEsquemas.EsquemaEcf((int)TipoComprobanteFiscal.CreditoFiscal)));
        var item = XElement.Parse(emitido.Xml).Element("DetallesItems")!.Element("Item")!;
        decimal Valor(XElement e, string nombre) => decimal.Parse(e.Element(nombre)!.Value, invariante);
        var descuento = Valor(item, "DescuentoMonto");
        Assert.Equal(Valor(item, "MontoItem"), Montos.Redondear(Valor(item, "PrecioUnitarioItem") * Valor(item, "CantidadItem")) - descuento);
        Assert.Equal(descuento, item.Element("TablaSubDescuento")!.Elements("SubDescuento").Sum(s => Valor(s, "MontoSubDescuento")));
    }

    [Fact]
    public void Consumo_de_250_mil_o_mas_va_completo_sin_resumen()
    {
        using var certificado = CertificadoPrueba();
        var venta = Venta(TipoComprobanteFiscal.Consumo, new ClienteVenta("Juan Pérez", "00112345678"), 2,
            Linea("PLA-01", 500, 500m, TasaItbis.General));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        Assert.False(emitido.EsResumen);
        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF32"));
    }

    [Fact]
    public void Una_cantidad_con_mas_de_dos_decimales_se_informa_sin_romper_el_xsd()
    {
        using var certificado = CertificadoPrueba();
        var venta = Venta(TipoComprobanteFiscal.Consumo, ClienteVenta.Consumidor, 3, Linea("CLV-LB", 0.125m, 95m, TasaItbis.General));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF32"));
        var item = XElement.Parse(emitido.Xml).Element("DetallesItems")!.Element("Item")!;
        Assert.Equal("0.13", item.Element("CantidadItem")!.Value);
        Assert.Equal(venta.Total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), item.Element("MontoItem")!.Value);
    }

    [Fact]
    public void Alterar_un_comprobante_firmado_invalida_la_firma()
    {
        using var certificado = CertificadoPrueba();
        var venta = Venta(TipoComprobanteFiscal.Consumo, ClienteVenta.Consumidor, 4, Linea("A", 1, 100m, TasaItbis.General));
        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        var alterado = emitido.Xml.Replace("<MontoTotal>100.00</MontoTotal>", "<MontoTotal>10.00</MontoTotal>");

        Assert.NotEqual(emitido.Xml, alterado);
        Assert.False(FirmadorXml.Verificar(alterado, out _));
    }

    [Fact]
    public void Un_xml_que_no_cumple_el_xsd_no_se_emite()
    {
        using var certificado = CertificadoPrueba();
        var emisorSinRnc = Emisor with { Rnc = "123" };
        var venta = Venta(TipoComprobanteFiscal.Consumo, ClienteVenta.Consumidor, 5, Linea("A", 1, 100m, TasaItbis.General));

        var error = Assert.Throws<ComprobanteInvalidoException>(() => EmisionComprobante.Emitir(venta, emisorSinRnc, certificado, Ahora));
        Assert.Contains("RNCEmisor", error.Message);
    }

    [Fact]
    public void La_anulacion_de_secuencias_cumple_el_xsd()
    {
        using var certificado = CertificadoPrueba();
        var xml = GeneradorAnecf.Crear("101000001", Ahora,
        [
            new TramoAnulado(TipoComprobanteFiscal.Consumo, 1009, 1500),
            new TramoAnulado(TipoComprobanteFiscal.Consumo, 2001, 2010),
            new TramoAnulado(TipoComprobanteFiscal.CreditoFiscal, 51, 100),
        ]);

        var (firmado, _) = FirmadorXml.Firmar(xml, certificado);

        Assert.Empty(ValidadorEsquemas.Validar(firmado, ValidadorEsquemas.Anecf));
        var raiz = XElement.Parse(firmado);
        Assert.Equal("552", raiz.Element("Encabezado")!.Element("CantidadeNCFAnulados")!.Value);
        Assert.Equal(2, raiz.Element("DetalleAnulacion")!.Elements("Anulacion").Count());
        Assert.Contains("<SecuenciaeNCFDesde>E320000001009</SecuenciaeNCFDesde>", firmado);
    }

    [Fact]
    public void Los_ejemplos_firmados_de_la_dgii_cumplen_el_esquema()
    {
        var carpeta = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "documentacion", "ejemplos-xml");
        var ejemplo = File.ReadAllText(Path.Combine(carpeta, "31_018450446_E310000443787_cce0312f7f2e.xml"));

        Assert.Empty(ValidadorEsquemas.Validar(ejemplo, "ECF31"));
    }

    [Fact]
    public void El_qr_apunta_a_la_consulta_del_timbre_del_ambiente()
    {
        var firma = new DateTimeOffset(2026, 11, 20, 15, 30, 5, TimeSpan.Zero);

        var completo = UrlsDgii.Timbre(AmbienteDgii.Certificacion, false, "101000001", "131922058", "E310000000007",
            new DateOnly(2026, 11, 20), 6148.40m, firma, "aB+3/x");
        Assert.Equal(
            "https://ecf.dgii.gov.do/certecf/consultatimbre?RncEmisor=101000001&RncComprador=131922058&ENCF=E310000000007" +
            "&FechaEmision=20-11-2026&MontoTotal=6148.40&FechaFirma=20-11-2026%2011%3A30%3A05&CodigoSeguridad=aB%2B3%2Fx", completo);

        var resumen = UrlsDgii.Timbre(AmbienteDgii.Produccion, true, "101000001", null, "E320000000001", new DateOnly(2026, 11, 20), 605m, firma, "abc123");
        Assert.Equal("https://fc.dgii.gov.do/ecf/consultatimbrefc?RncEmisor=101000001&ENCF=E320000000001&MontoTotal=605.00&CodigoSeguridad=abc123", resumen);
    }
}
