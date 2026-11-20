using System.Xml.Linq;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Fiscal.Comprobantes;

/// <summary>Tramo de e-NCF que nunca se usó y se anula ante la DGII.</summary>
public sealed record TramoAnulado(TipoComprobanteFiscal Tipo, long Desde, long Hasta)
{
    public long Cantidad => Hasta - Desde + 1;
}

/// <summary>Anulación de secuencias no usadas (ANECF, formato DGII v1.0).</summary>
public static class GeneradorAnecf
{
    public const int MaximoTipos = 10;

    public static string Crear(string rncEmisor, DateTimeOffset fecha, IReadOnlyList<TramoAnulado> tramos)
    {
        if (tramos.Count == 0)
        {
            throw new ArgumentException("Indique al menos un tramo a anular.", nameof(tramos));
        }

        var porTipo = tramos.GroupBy(t => t.Tipo).OrderBy(g => g.Key).ToList();
        if (porTipo.Count > MaximoTipos)
        {
            throw new ArgumentException($"Una anulación admite hasta {MaximoTipos} tipos de comprobante.", nameof(tramos));
        }

        var linea = 1;
        var raiz = new XElement("ANECF",
            new XElement("Encabezado",
                new XElement("Version", "1.0"),
                new XElement("RncEmisor", FormatoFiscal.SoloDigitos(rncEmisor)),
                new XElement("CantidadeNCFAnulados", tramos.Sum(t => t.Cantidad)),
                new XElement("FechaHoraAnulacioneNCF", FormatoFiscal.FechaHora(fecha))),
            new XElement("DetalleAnulacion", porTipo.Select(g =>
                new XElement("Anulacion",
                    new XElement("NoLinea", linea++),
                    new XElement("TipoeCF", (int)g.Key),
                    new XElement("TablaRangoSecuenciasAnuladaseNCF", g.OrderBy(t => t.Desde).Select(t =>
                        new XElement("Secuencias",
                            new XElement("SecuenciaeNCFDesde", NumeroENcf.Formatear(t.Tipo, t.Desde)),
                            new XElement("SecuenciaeNCFHasta", NumeroENcf.Formatear(t.Tipo, t.Hasta))))),
                    new XElement("CantidadeNCFAnulados", g.Sum(t => t.Cantidad))))));

        return raiz.ToString(SaveOptions.DisableFormatting);
    }
}
