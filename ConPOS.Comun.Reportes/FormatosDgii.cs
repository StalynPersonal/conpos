using System.Globalization;
using System.Text;

namespace ConPOS.Comun.Reportes;

/// <summary>Forma de pago del formato 606 (verificar la tabla vigente de la DGII).</summary>
public enum FormaPago606
{
    Efectivo = 1,
    ChequeTransferenciaDeposito = 2,
    Tarjeta = 3,
    Credito = 4,
    Permuta = 5,
    NotaCredito = 6,
    Mixto = 7,
}

/// <summary>Una compra o un gasto con comprobante fiscal (una línea del 606).</summary>
/// <param name="TipoRetencionIsr">Código de la tabla de tipos de retención de la DGII; null si no hubo retención.</param>
public sealed record Registro606(
    string RncCedula,
    int TipoBienServicio,
    string Ncf,
    string? NcfModificado,
    DateOnly FechaComprobante,
    DateOnly? FechaPago,
    decimal MontoServicios,
    decimal MontoBienes,
    decimal ItbisFacturado,
    decimal ItbisRetenido,
    decimal ItbisLlevadoAlCosto,
    int? TipoRetencionIsr,
    decimal IsrRetenido,
    FormaPago606 FormaPago);

/// <summary>Un comprobante de venta emitido (una línea del 607). Las formas de pago suman el monto con ITBIS.</summary>
public sealed record Registro607(
    string? RncCedula,
    string Ncf,
    string? NcfModificado,
    DateOnly FechaComprobante,
    decimal MontoFacturado,
    decimal ItbisFacturado,
    decimal Efectivo,
    decimal ChequeTransferenciaDeposito,
    decimal Tarjeta,
    decimal Credito,
    int TipoIngreso = 1,
    decimal OtrasFormas = 0);

/// <summary>
/// Formatos de envío de datos 606 (compras de bienes y servicios) y 607 (ventas) en texto separado por barras,
/// como los genera la herramienta de la DGII: una línea de encabezado (formato|RNC|período|cantidad) y una por
/// comprobante, con 23 campos. Los montos van con punto decimal y dos decimales; las fechas AAAAMMDD.
/// Orden de campos y tablas de códigos tomados de la guía de la DGII: verificar la versión vigente antes de enviar.
/// </summary>
public static class FormatosDgii
{
    public const string TipoContenido = "text/plain";

    public static string Generar606(string rncEmpresa, int anio, int mes, IReadOnlyList<Registro606> registros)
    {
        var sb = Encabezado("606", rncEmpresa, anio, mes, registros.Count);
        foreach (var r in registros)
        {
            var total = r.MontoServicios + r.MontoBienes;
            var itbisPorAdelantar = r.ItbisFacturado - r.ItbisLlevadoAlCosto;
            Linea(sb,
                Documento(r.RncCedula), TipoIdentificacion(r.RncCedula), r.TipoBienServicio.ToString("00", CultureInfo.InvariantCulture), r.Ncf, r.NcfModificado,
                Fecha(r.FechaComprobante), r.FechaPago is { } pago ? Fecha(pago) : null,
                Monto(r.MontoServicios), Monto(r.MontoBienes), Monto(total), Monto(r.ItbisFacturado), Opcional(r.ItbisRetenido),
                null, Opcional(r.ItbisLlevadoAlCosto), Monto(itbisPorAdelantar), null,
                r.TipoRetencionIsr?.ToString("00", CultureInfo.InvariantCulture), Opcional(r.IsrRetenido), null, null, null, null,
                ((int)r.FormaPago).ToString("00", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    public static string Generar607(string rncEmpresa, int anio, int mes, IReadOnlyList<Registro607> registros)
    {
        var sb = Encabezado("607", rncEmpresa, anio, mes, registros.Count);
        foreach (var r in registros)
        {
            Linea(sb,
                Documento(r.RncCedula), TipoIdentificacion(r.RncCedula), r.Ncf, r.NcfModificado, r.TipoIngreso.ToString("00", CultureInfo.InvariantCulture),
                Fecha(r.FechaComprobante), null, Monto(r.MontoFacturado), Monto(r.ItbisFacturado),
                null, null, null, null, null, null, null,
                Opcional(r.Efectivo), Opcional(r.ChequeTransferenciaDeposito), Opcional(r.Tarjeta), Opcional(r.Credito), null, null, Opcional(r.OtrasFormas));
        }

        return sb.ToString();
    }

    /// <summary>1 = RNC (9 dígitos), 2 = cédula (11 dígitos), vacío si no hay documento.</summary>
    public static string? TipoIdentificacion(string? documento) => Documento(documento) switch
    {
        { Length: 9 } => "1",
        { Length: 11 } => "2",
        _ => null,
    };

    private static string? Documento(string? documento) =>
        string.IsNullOrWhiteSpace(documento) ? null : new string(documento.Where(char.IsAsciiDigit).ToArray());

    private static StringBuilder Encabezado(string formato, string rnc, int anio, int mes, int cantidad)
    {
        if (mes is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(mes));
        }

        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"{formato}|{Documento(rnc)}|{anio:0000}{mes:00}|{cantidad}\r\n");
        return sb;
    }

    private static void Linea(StringBuilder sb, params string?[] campos) => sb.Append(string.Join('|', campos.Select(c => c ?? string.Empty))).Append("\r\n");

    private static string Fecha(DateOnly fecha) => fecha.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static string Monto(decimal monto) => decimal.Round(monto, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static string? Opcional(decimal monto) => monto == 0 ? null : Monto(monto);
}
