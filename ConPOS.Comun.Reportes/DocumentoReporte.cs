using System.Globalization;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Reportes;

/// <summary>Cómo se muestra y exporta el valor de una columna.</summary>
public enum TipoColumna
{
    Texto = 1,
    Entero = 2,

    /// <summary>Cantidades con hasta 4 decimales (venta fraccionada).</summary>
    Cantidad = 3,

    Moneda = 4,

    /// <summary>El valor va de 0 a 100.</summary>
    Porcentaje = 5,

    Fecha = 6,
    FechaHora = 7,
}

public sealed record ColumnaReporte(string Titulo, TipoColumna Tipo = TipoColumna.Texto)
{
    public bool AlineadaDerecha => Tipo is TipoColumna.Entero or TipoColumna.Cantidad or TipoColumna.Moneda or TipoColumna.Porcentaje;
}

/// <summary>Una tabla del reporte. Los valores son string, int, long, decimal, DateOnly o DateTimeOffset (o null).</summary>
public sealed record SeccionReporte(
    string Titulo,
    IReadOnlyList<ColumnaReporte> Columnas,
    IReadOnlyList<IReadOnlyList<object?>> Filas,
    IReadOnlyList<object?>? Totales = null);

/// <summary>
/// Reporte listo para mostrar en pantalla o exportar a Excel y PDF. Las <see cref="Avisos"/> advierten, por ejemplo,
/// que faltan datos de una caja sin sincronizar o que el reporte es solo de esta caja.
/// </summary>
public sealed record DocumentoReporte(
    string Titulo,
    string Empresa,
    string Periodo,
    DateTimeOffset GeneradoEn,
    IReadOnlyList<string> Avisos,
    IReadOnlyList<SeccionReporte> Secciones,
    bool Grafico = true)
{
    /// <summary>Nombre de archivo sin caracteres raros: "ventas-por-producto-20261120-1530.xlsx".</summary>
    public string NombreArchivo(string extension)
    {
        var baseNombre = new string(FormatoReporte.SinAcentos(Titulo).ToLowerInvariant()
            .Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        while (baseNombre.Contains("--", StringComparison.Ordinal))
        {
            baseNombre = baseNombre.Replace("--", "-", StringComparison.Ordinal);
        }

        return $"{baseNombre.Trim('-')}-{GeneradoEn.ToOffset(HoraDominicana.Desfase):yyyyMMdd-HHmm}.{extension}";
    }
}

/// <summary>Formato de los valores como se ven en pantalla y en el PDF (convenciones de la República Dominicana).</summary>
public static class FormatoReporte
{
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    public static string Texto(object? valor, TipoColumna tipo) => valor switch
    {
        null => string.Empty,
        string s => s,
        DateOnly d => d.ToString("dd/MM/yyyy", Cultura),
        DateTimeOffset f => f.ToOffset(HoraDominicana.Desfase).ToString(tipo == TipoColumna.Fecha ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm", Cultura),
        decimal m => tipo switch
        {
            TipoColumna.Entero => m.ToString("#,##0", Cultura),
            TipoColumna.Cantidad => m.ToString("#,##0.####", Cultura),
            TipoColumna.Porcentaje => m.ToString("0.00", Cultura) + " %",
            _ => m.ToString("#,##0.00", Cultura),
        },
        int or long => Convert.ToDecimal(valor, Cultura).ToString(tipo == TipoColumna.Moneda ? "#,##0.00" : "#,##0", Cultura),
        bool b => b ? "Sí" : "No",
        _ => Convert.ToString(valor, Cultura) ?? string.Empty,
    };

    /// <summary>Margen sobre la venta: (venta − costo) / venta × 100; 0 si no hubo venta.</summary>
    public static decimal Margen(decimal venta, decimal costo) =>
        venta == 0 ? 0 : decimal.Round((venta - costo) / venta * 100, 2, MidpointRounding.AwayFromZero);

    public static string SinAcentos(string texto)
    {
        var normalizado = texto.Normalize(System.Text.NormalizationForm.FormD);
        return new string(normalizado.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
            .Normalize(System.Text.NormalizationForm.FormC);
    }
}
