using System.Globalization;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Fiscal;

/// <summary>Formatos de fecha, hora y montos que exige el formato e-CF.</summary>
public static class FormatoFiscal
{
    private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

    /// <summary>dd-MM-AAAA (fecha de la República Dominicana).</summary>
    public static string Fecha(DateOnly fecha) => fecha.ToString("dd-MM-yyyy", Invariante);

    /// <summary>dd-MM-AAAA HH:mm:ss en hora de la República Dominicana.</summary>
    public static string FechaHora(DateTimeOffset momento) => momento.ToOffset(HoraDominicana.Desfase).ToString("dd-MM-yyyy HH:mm:ss", Invariante);

    /// <summary>Monto con 2 decimales y punto decimal, sin separador de miles.</summary>
    public static string Monto(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero).ToString("0.00", Invariante);

    /// <summary>Precio unitario: hasta 4 decimales.</summary>
    public static string Precio(decimal valor) => decimal.Round(valor, 4, MidpointRounding.AwayFromZero).ToString("0.00##", Invariante);

    /// <summary>Solo los dígitos de un RNC o cédula.</summary>
    public static string SoloDigitos(string? valor) => new((valor ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    /// <summary>Recorta un texto al largo máximo del campo (los campos alfanuméricos no admiten más).</summary>
    public static string Recortar(string? valor, int maximo)
    {
        var limpio = (valor ?? string.Empty).Trim();
        return limpio.Length <= maximo ? limpio : limpio[..maximo].TrimEnd();
    }
}
