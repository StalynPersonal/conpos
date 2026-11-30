using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Fiscal.Esquemas;
using ConPOS.Comun.Fiscal.Firma;

namespace ConPOS.Comun.Fiscal.Comprobantes;

/// <summary>El XML no cumple el XSD de la DGII: no se puede enviar así.</summary>
public sealed class ComprobanteInvalidoException(string esquema, IReadOnlyList<string> errores)
    : Exception($"El comprobante no cumple el esquema {esquema} de la DGII: {string.Join(" | ", errores.Take(5))}")
{
    public IReadOnlyList<string> Errores { get; } = errores;
}

/// <summary>e-CF firmado y, si corresponde, su resumen RFCE firmado.</summary>
public sealed record ComprobanteEmitido(
    string ENcf,
    TipoComprobanteFiscal Tipo,
    string Xml,
    string CodigoSeguridad,
    DateTimeOffset FechaFirma,
    bool EsResumen,
    string? XmlResumen);

/// <summary>
/// Emisión del e-CF en la caja (flujo 3.10): arma el XML, lo firma con el certificado de la caja y lo
/// valida contra el XSD. Para las E32 menores de RD$250,000 arma y firma también el RFCE.
/// </summary>
public static class EmisionComprobante
{
    public static ComprobanteEmitido Emitir(
        Venta venta, EmisorFiscal emisor, X509Certificate2 certificado, DateTimeOffset fechaFirma, bool precioIncluyeItbis = true)
    {
        var tipo = venta.TipoComprobante;
        var (xml, valorFirma) = FirmadorXml.Firmar(GeneradorEcf.Crear(venta, emisor, fechaFirma, precioIncluyeItbis), certificado);
        Validar(xml, ValidadorEsquemas.EsquemaEcf((int)tipo));
        var codigo = FirmadorXml.CodigoSeguridad(valorFirma);

        string? resumen = null;
        var esResumen = GeneradorEcf.VaConResumen(venta);
        if (esResumen)
        {
            (resumen, _) = FirmadorXml.Firmar(GeneradorEcf.CrearResumen(venta, emisor, codigo), certificado);
            Validar(resumen, ValidadorEsquemas.Rfce);
        }

        return new ComprobanteEmitido(venta.ENcf!, tipo, xml, codigo, fechaFirma, esResumen, resumen);
    }

    /// <summary>Nota de crédito (E34) de una devolución, firmada y validada contra su XSD.</summary>
    public static ComprobanteEmitido EmitirNotaCredito(
        Devolucion devolucion, EmisorFiscal emisor, X509Certificate2 certificado, DateTimeOffset fechaFirma, bool precioIncluyeItbis = true)
    {
        var (xml, valorFirma) = FirmadorXml.Firmar(GeneradorEcf.CrearNotaCredito(devolucion, emisor, fechaFirma, precioIncluyeItbis), certificado);
        Validar(xml, ValidadorEsquemas.EsquemaEcf(34));
        return new ComprobanteEmitido(devolucion.ENcf!, TipoComprobanteFiscal.NotaCredito, xml, FirmadorXml.CodigoSeguridad(valorFirma), fechaFirma, false, null);
    }

    /// <summary>Nota de débito (E33) firmada con el certificado del servidor.</summary>
    public static ComprobanteEmitido EmitirNotaDebito(NotaDebito nota, EmisorFiscal emisor, X509Certificate2 certificado, DateTimeOffset fechaFirma)
    {
        var (xml, valorFirma) = FirmadorXml.Firmar(GeneradorEcf.CrearNotaDebito(nota, emisor, fechaFirma), certificado);
        Validar(xml, ValidadorEsquemas.EsquemaEcf(33));
        return new ComprobanteEmitido(nota.ENcf!, TipoComprobanteFiscal.NotaDebito, xml, FirmadorXml.CodigoSeguridad(valorFirma), fechaFirma, false, null);
    }

    /// <summary>Comprobante de compras (E41) firmado con el certificado del servidor.</summary>
    public static ComprobanteEmitido EmitirCompra(
        RecepcionCompra recepcion, Suplidor suplidor, EmisorFiscal emisor, DateOnly vencimientoSecuencia, X509Certificate2 certificado, DateTimeOffset fechaFirma)
    {
        var (xml, valorFirma) = FirmadorXml.Firmar(GeneradorEcf.CrearCompra(recepcion, suplidor, emisor, vencimientoSecuencia, fechaFirma), certificado);
        Validar(xml, ValidadorEsquemas.EsquemaEcf(41));
        return new ComprobanteEmitido(recepcion.ENcf!, TipoComprobanteFiscal.Compras, xml, FirmadorXml.CodigoSeguridad(valorFirma), fechaFirma, false, null);
    }

    /// <summary>Comprobante de gastos menores (E43) firmado con el certificado del servidor.</summary>
    public static ComprobanteEmitido EmitirGastoMenor(
        Gasto gasto, EmisorFiscal emisor, DateOnly vencimientoSecuencia, X509Certificate2 certificado, DateTimeOffset fechaFirma)
    {
        var (xml, valorFirma) = FirmadorXml.Firmar(GeneradorEcf.CrearGastoMenor(gasto, emisor, vencimientoSecuencia, fechaFirma), certificado);
        Validar(xml, ValidadorEsquemas.EsquemaEcf(43));
        return new ComprobanteEmitido(gasto.ENcf!, TipoComprobanteFiscal.GastosMenores, xml, FirmadorXml.CodigoSeguridad(valorFirma), fechaFirma, false, null);
    }

    /// <summary>Datos que se leen de un e-CF firmado (el servidor los usa al recibirlo de la caja).</summary>
    public static (string ENcf, int Tipo, string RncEmisor, string? RncComprador, decimal MontoTotal, string FechaEmision) Leer(string xml)
    {
        var raiz = XElement.Parse(xml);
        var encabezado = raiz.Element("Encabezado") ?? throw new FormatException("El e-CF no tiene encabezado.");
        string Valor(params string[] ruta)
        {
            XElement? actual = encabezado;
            foreach (var paso in ruta)
            {
                actual = actual?.Element(paso);
            }

            return actual?.Value ?? string.Empty;
        }

        return (
            Valor("IdDoc", "eNCF"),
            int.Parse(Valor("IdDoc", "TipoeCF")),
            Valor("Emisor", "RNCEmisor"),
            Valor("Comprador", "RNCComprador") is { Length: > 0 } rnc ? rnc : null,
            decimal.Parse(Valor("Totales", "MontoTotal"), System.Globalization.CultureInfo.InvariantCulture),
            Valor("Emisor", "FechaEmision"));
    }

    private static void Validar(string xml, string esquema)
    {
        var errores = ValidadorEsquemas.Validar(xml, esquema);
        if (errores.Count > 0)
        {
            throw new ComprobanteInvalidoException(esquema, errores);
        }
    }
}
