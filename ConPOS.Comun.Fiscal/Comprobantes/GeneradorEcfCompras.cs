using System.Xml.Linq;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Fiscal.Comprobantes;

/// <summary>Comprobantes que emite el servidor: compras a informales (E41) y gastos menores (E43).</summary>
public static partial class GeneradorEcf
{
    /// <summary>
    /// Comprobante de compras (E41) a un suplidor informal. La empresa es el emisor y el suplidor va como
    /// comprador. Los montos de las líneas van sin ITBIS (IndicadorMontoGravado = 0) y cada línea lleva la
    /// retención de ITBIS y de ISR (verificar porcentajes vigentes, ADR 0013).
    /// </summary>
    public static string CrearCompra(RecepcionCompra recepcion, Suplidor suplidor, EmisorFiscal emisor, DateOnly vencimientoSecuencia, DateTimeOffset fechaFirma)
    {
        if (recepcion.ENcf is null)
        {
            throw new InvalidOperationException("La recepción no tiene e-NCF.");
        }

        var lineas = recepcion.Lineas.OrderBy(l => l.Orden).ToList();
        var general = lineas.Where(l => l.TasaItbis == TasaItbis.General).ToList();
        var reducida = lineas.Where(l => l.TasaItbis == TasaItbis.Reducida).ToList();
        var exento = lineas.Where(l => l.TasaItbis == TasaItbis.Exento).ToList();
        var hayGravados = general.Count + reducida.Count > 0;

        var raiz = new XElement("ECF",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                new XElement("IdDoc",
                    new XElement("TipoeCF", 41),
                    new XElement("eNCF", recepcion.ENcf),
                    new XElement("FechaVencimientoSecuencia", FormatoFiscal.Fecha(vencimientoSecuencia)),
                    hayGravados ? new XElement("IndicadorMontoGravado", 0) : null,
                    new XElement("TipoPago", recepcion.Condicion == CondicionPago.Credito ? 2 : 1),
                    recepcion.Vencimiento is { } limite ? new XElement("FechaLimitePago", FormatoFiscal.Fecha(limite)) : null),
                Emisor(recepcion.NumeroTexto, recepcion.Fecha, emisor),
                new XElement("Comprador",
                    new XElement("RNCComprador", suplidor.Documento),
                    new XElement("RazonSocialComprador", FormatoFiscal.Recortar(suplidor.Nombre, 150))),
                new XElement("Totales",
                    hayGravados ? new XElement("MontoGravadoTotal", FormatoFiscal.Monto(general.Sum(l => l.Subtotal) + reducida.Sum(l => l.Subtotal))) : null,
                    general.Count > 0 ? new XElement("MontoGravadoI1", FormatoFiscal.Monto(general.Sum(l => l.Subtotal))) : null,
                    reducida.Count > 0 ? new XElement("MontoGravadoI2", FormatoFiscal.Monto(reducida.Sum(l => l.Subtotal))) : null,
                    exento.Count > 0 ? new XElement("MontoExento", FormatoFiscal.Monto(exento.Sum(l => l.Subtotal))) : null,
                    general.Count > 0 ? new XElement("ITBIS1", 18) : null,
                    reducida.Count > 0 ? new XElement("ITBIS2", 16) : null,
                    hayGravados ? new XElement("TotalITBIS", FormatoFiscal.Monto(recepcion.Itbis)) : null,
                    general.Count > 0 ? new XElement("TotalITBIS1", FormatoFiscal.Monto(general.Sum(l => l.Itbis))) : null,
                    reducida.Count > 0 ? new XElement("TotalITBIS2", FormatoFiscal.Monto(reducida.Sum(l => l.Itbis))) : null,
                    new XElement("MontoTotal", FormatoFiscal.Monto(recepcion.Total)),
                    new XElement("TotalITBISRetenido", FormatoFiscal.Monto(recepcion.ItbisRetenido)),
                    new XElement("TotalISRRetencion", FormatoFiscal.Monto(recepcion.IsrRetenido)))),
            new XElement("DetallesItems", lineas.Select(l => new XElement("Item",
                new XElement("NumeroLinea", l.Orden),
                new XElement("TablaCodigosItem",
                    new XElement("CodigosItem", new XElement("TipoCodigo", "Interna"), new XElement("CodigoItem", FormatoFiscal.Recortar(l.Codigo, 35)))),
                new XElement("IndicadorFacturacion", IndicadorFacturacion(l.TasaItbis)),
                new XElement("Retencion",
                    new XElement("IndicadorAgenteRetencionoPercepcion", 1),
                    new XElement("MontoITBISRetenido", FormatoFiscal.Monto(l.Itbis)),
                    new XElement("MontoISRRetenido", FormatoFiscal.Monto(l.IsrRetenido(recepcion.PorcentajeIsrRetenido)))),
                new XElement("NombreItem", FormatoFiscal.Recortar(l.Descripcion, 80)),
                new XElement("IndicadorBienoServicio", 1),
                new XElement("CantidadItem", FormatoFiscal.Monto(decimal.Round(l.Cantidad, 2, MidpointRounding.AwayFromZero) is var c && c > 0 ? c : 0.01m)),
                new XElement("PrecioUnitarioItem", FormatoFiscal.Precio(l.Cantidad == decimal.Round(l.Cantidad, 2) ? l.CostoUnitario : l.Subtotal / Math.Max(0.01m, decimal.Round(l.Cantidad, 2)))),
                new XElement("MontoItem", FormatoFiscal.Monto(l.Subtotal))))),
            new XElement("FechaHoraFirma", FormatoFiscal.FechaHora(fechaFirma)));

        return raiz.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Comprobante de gastos menores (E43): un servicio exento por el total del gasto.</summary>
    public static string CrearGastoMenor(Gasto gasto, EmisorFiscal emisor, DateOnly vencimientoSecuencia, DateTimeOffset fechaFirma)
    {
        if (gasto.ENcf is null)
        {
            throw new InvalidOperationException("El gasto no tiene e-NCF.");
        }

        var raiz = new XElement("ECF",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                new XElement("IdDoc",
                    new XElement("TipoeCF", 43),
                    new XElement("eNCF", gasto.ENcf),
                    new XElement("FechaVencimientoSecuencia", FormatoFiscal.Fecha(vencimientoSecuencia)),
                    new XElement("TipoPago", 1)),
                Emisor(gasto.NumeroTexto, gasto.Fecha, emisor),
                new XElement("Totales",
                    new XElement("MontoExento", FormatoFiscal.Monto(gasto.Total)),
                    new XElement("MontoTotal", FormatoFiscal.Monto(gasto.Total)))),
            new XElement("DetallesItems",
                new XElement("Item",
                    new XElement("NumeroLinea", 1),
                    new XElement("IndicadorFacturacion", 4),
                    new XElement("NombreItem", FormatoFiscal.Recortar(gasto.Descripcion, 80)),
                    new XElement("IndicadorBienoServicio", 2),
                    new XElement("CantidadItem", "1.00"),
                    new XElement("PrecioUnitarioItem", FormatoFiscal.Precio(gasto.Total)),
                    new XElement("MontoItem", FormatoFiscal.Monto(gasto.Total)))),
            new XElement("FechaHoraFirma", FormatoFiscal.FechaHora(fechaFirma)));

        return raiz.ToString(SaveOptions.DisableFormatting);
    }
}
