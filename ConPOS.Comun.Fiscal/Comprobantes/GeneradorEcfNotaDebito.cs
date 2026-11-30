using System.Xml.Linq;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Fiscal.Comprobantes;

public static partial class GeneradorEcf
{
    /// <summary>
    /// Nota de débito (E33): un ítem con el concepto, a crédito, y la referencia al e-NCF de la venta (código 3, corrige
    /// montos). A diferencia del E34, lleva el vencimiento de la secuencia.
    /// </summary>
    public static string CrearNotaDebito(NotaDebito nota, EmisorFiscal emisor, DateTimeOffset fechaFirma)
    {
        if (nota.ENcf is null || nota.ENcfVence is not { } vence)
        {
            throw new InvalidOperationException("La nota de débito no tiene e-NCF.");
        }

        var desglose = nota.DesgloseItbis;
        var gravada = nota.TasaItbis != Dominio.Catalogo.TasaItbis.Exento;
        var raiz = new XElement("ECF",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                new XElement("IdDoc",
                    new XElement("TipoeCF", 33),
                    new XElement("eNCF", nota.ENcf),
                    new XElement("FechaVencimientoSecuencia", FormatoFiscal.Fecha(vence)),
                    gravada ? new XElement("IndicadorMontoGravado", 1) : null,
                    new XElement("TipoIngresos", "01"),
                    new XElement("TipoPago", 2)),
                Emisor(nota.NumeroTexto, nota.Fecha, emisor),
                Comprador(nota.ClienteNombre, nota.ClienteDocumento),
                Totales(desglose, nota.Total)),
            new XElement("DetallesItems",
                Item(1, nota.NumeroTexto, nota.Concepto, nota.TasaItbis, 1, nota.Total, nota.Total, 0, nota.Total, incluyeItbis: true)),
            new XElement("InformacionReferencia",
                new XElement("NCFModificado", nota.ENcfOriginal),
                new XElement("FechaNCFModificado", FormatoFiscal.Fecha(HoraDominicana.Fecha(nota.FechaVenta))),
                new XElement("CodigoModificacion", NotaDebito.CorrigeMontos),
                new XElement("RazonModificacion", FormatoFiscal.Recortar(nota.Motivo, 90))),
            new XElement("FechaHoraFirma", FormatoFiscal.FechaHora(fechaFirma)));

        return raiz.ToString(SaveOptions.DisableFormatting);
    }
}
