using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Catalogo;

/// <summary>Tasa de ITBIS del producto. El valor es el porcentaje.</summary>
public enum TasaItbis
{
    Exento = 0,
    Reducida = 16,
    General = 18,
}

/// <summary>Los precios de ConPOS incluyen ITBIS (ADR 0006). Aquí se desglosa la base imponible y el impuesto.</summary>
public static class Itbis
{
    public static decimal Porcentaje(TasaItbis tasa) => tasa switch
    {
        TasaItbis.Exento => 0m,
        TasaItbis.Reducida => 16m,
        TasaItbis.General => 18m,
        _ => throw new DominioException("Tasa de ITBIS no reconocida."),
    };

    public static (decimal BaseImponible, decimal Impuesto) Desglosar(decimal totalConItbis, TasaItbis tasa)
    {
        var porcentaje = Porcentaje(tasa);
        var baseImponible = Montos.Redondear(totalConItbis / (1 + porcentaje / 100m));
        return (baseImponible, totalConItbis - baseImponible);
    }

    /// <summary>
    /// Base e ITBIS de un documento, por tasa: se suman los montos con ITBIS de las líneas de cada tasa y
    /// se desglosa una sola vez (regla de la DGII con montos con ITBIS incluido: suma de ítems ÷ (1 + tasa)).
    /// Así base + ITBIS de cada tasa da exactamente la suma de las líneas.
    /// </summary>
    public static IReadOnlyList<DesgloseTasa> DesglosarDocumento(IEnumerable<(decimal TotalConItbis, TasaItbis Tasa)> lineas) =>
        lineas
            .GroupBy(l => l.Tasa)
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var total = g.Sum(l => l.TotalConItbis);
                var (baseImponible, impuesto) = Desglosar(total, g.Key);
                return new DesgloseTasa(g.Key, total, baseImponible, impuesto);
            })
            .ToList();
}

/// <param name="Total">Suma de los montos con ITBIS de las líneas de esa tasa.</param>
public sealed record DesgloseTasa(TasaItbis Tasa, decimal Total, decimal BaseImponible, decimal Itbis);

public static class Montos
{
    /// <summary>Redondeo comercial a 2 decimales (0.005 sube).</summary>
    public static decimal Redondear(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
}
