using System.Globalization;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Fiscal.Dgii;

/// <summary>
/// Direcciones de los servicios de la DGII por ambiente. Las rutas siguen la documentación técnica de
/// facturación electrónica de la DGII (verificar contra la versión vigente antes de producción, ADR 0011).
/// </summary>
public static class UrlsDgii
{
    public const string ServidorEcf = "https://ecf.dgii.gov.do";
    public const string ServidorFc = "https://fc.dgii.gov.do";

    public static string Segmento(AmbienteDgii ambiente) => ambiente switch
    {
        AmbienteDgii.Pruebas => "testecf",
        AmbienteDgii.Certificacion => "certecf",
        AmbienteDgii.Produccion => "ecf",
        _ => throw new ArgumentOutOfRangeException(nameof(ambiente)),
    };

    public static string Semilla(AmbienteDgii a) => $"{ServidorEcf}/{Segmento(a)}/autenticacion/api/autenticacion/semilla";
    public static string ValidarSemilla(AmbienteDgii a) => $"{ServidorEcf}/{Segmento(a)}/autenticacion/api/autenticacion/validarsemilla";
    public static string RecepcionEcf(AmbienteDgii a) => $"{ServidorEcf}/{Segmento(a)}/recepcion/api/facturaselectronicas";
    public static string ConsultaEstado(AmbienteDgii a, string trackId) =>
        $"{ServidorEcf}/{Segmento(a)}/consultaresultado/api/consultas/estado?trackid={Uri.EscapeDataString(trackId)}";
    public static string RecepcionResumen(AmbienteDgii a) => $"{ServidorFc}/{Segmento(a)}/recepcionfc/api/recepcion/ecf";
    public static string AnulacionRangos(AmbienteDgii a) => $"{ServidorEcf}/{Segmento(a)}/anulacionrangos/api/operaciones/anularrango";

    /// <summary>
    /// Enlace del código QR de la representación impresa: la consulta del timbre en la DGII. Las facturas
    /// de consumo menores de RD$250,000 (que se informan con RFCE) usan la consulta del servidor "fc".
    /// </summary>
    public static string Timbre(
        AmbienteDgii ambiente, bool esResumen, string rncEmisor, string? rncComprador, string encf, DateOnly fechaEmision,
        decimal montoTotal, DateTimeOffset fechaFirma, string codigoSeguridad)
    {
        var monto = montoTotal.ToString("0.00", CultureInfo.InvariantCulture);
        var codigo = Uri.EscapeDataString(codigoSeguridad);
        if (esResumen)
        {
            return $"{ServidorFc}/{Segmento(ambiente)}/consultatimbrefc?RncEmisor={rncEmisor}&ENCF={encf}&MontoTotal={monto}&CodigoSeguridad={codigo}";
        }

        return $"{ServidorEcf}/{Segmento(ambiente)}/consultatimbre?RncEmisor={rncEmisor}" +
               (string.IsNullOrEmpty(rncComprador) ? "" : $"&RncComprador={rncComprador}") +
               $"&ENCF={encf}&FechaEmision={FormatoFiscal.Fecha(fechaEmision)}&MontoTotal={monto}" +
               $"&FechaFirma={Uri.EscapeDataString(FormatoFiscal.FechaHora(fechaFirma))}&CodigoSeguridad={codigo}";
    }
}
