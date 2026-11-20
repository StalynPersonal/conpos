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
}

public static class Montos
{
    /// <summary>Redondeo comercial a 2 decimales (0.005 sube).</summary>
    public static decimal Redondear(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
}
