using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Clientes;

/// <summary>
/// Programa de puntos de fidelidad (panel > Configuración): el cliente registrado gana <see cref="PuntosPorMonto"/>
/// punto(s) por cada <see cref="MontoPorPunto"/> pesos pagados (con ITBIS). Los puntos son enteros: lo que no llega
/// al monto no se acumula. Las ventas a crédito ganan al pagar (con los abonos). Cada punto vale
/// <see cref="ValorPunto"/> pesos al canjearlo como forma de pago.
/// </summary>
public sealed record ProgramaPuntos(
    bool Activo, decimal MontoPorPunto, int PuntosPorMonto, decimal ValorPunto, int MinimoCanje, int MesesVencimiento)
{
    public static ProgramaPuntos Inactivo { get; } = new(false, 1000m, 1, 10m, 10, 0);

    /// <summary>Días antes de vencer en que se avisa ("vencen en los próximos 30 días").</summary>
    public const int DiasAvisoVencimiento = 30;

    /// <summary>Los puntos ganados antes de este instante ya vencieron (null si no vencen).</summary>
    public DateTimeOffset? CorteVencimiento(DateTimeOffset ahora) =>
        Activo && MesesVencimiento > 0 ? ahora.AddMonths(-MesesVencimiento) : null;

    /// <summary>Los ganados antes de este instante vencen dentro de los próximos <see cref="DiasAvisoVencimiento"/> días.</summary>
    public DateTimeOffset? CorteAviso(DateTimeOffset ahora) => CorteVencimiento(ahora)?.AddDays(DiasAvisoVencimiento);

    /// <summary>Puntos que gana un monto pagado (ya con ITBIS y solo lo que acumula).</summary>
    public int Calcular(decimal monto) =>
        Activo && MontoPorPunto > 0 && PuntosPorMonto > 0 && monto > 0
            ? (int)Math.Floor(monto / MontoPorPunto) * PuntosPorMonto
            : 0;

    /// <summary>Valor en pesos de una cantidad de puntos.</summary>
    public decimal Valor(int puntos) => Math.Round(Math.Max(0, puntos) * ValorPunto, 2);

    /// <summary>Puntos que equivalen a un monto canjeado; null si el monto no es de puntos enteros.</summary>
    public int? PuntosDeMonto(decimal monto)
    {
        if (ValorPunto <= 0 || monto <= 0)
        {
            return null;
        }

        var puntos = (int)Math.Round(monto / ValorPunto, MidpointRounding.AwayFromZero);
        return puntos > 0 && Valor(puntos) == Math.Round(monto, 2) ? puntos : null;
    }

    /// <summary>Por qué no se pueden canjear esos puntos (programa inactivo, menos del mínimo o más de los que tiene); null si se puede.</summary>
    public string? MotivoNoCanje(int puntos, int saldo)
    {
        if (!Activo || ValorPunto <= 0)
        {
            return "El programa de puntos no está activo.";
        }

        if (puntos < Math.Max(1, MinimoCanje))
        {
            return $"El canje mínimo es de {Math.Max(1, MinimoCanje):N0} puntos.";
        }

        return puntos > saldo ? $"El cliente solo tiene {Math.Max(0, saldo):N0} puntos." : null;
    }

    /// <summary>
    /// Puntos a quitar por una devolución: la parte devuelta de los <paramref name="ganados"/> en la venta, según el
    /// total de lo que acumula. Se calcula con lo devuelto acumulado (antes y después), así varias devoluciones parciales
    /// nunca quitan más de lo que la venta ganó.
    /// </summary>
    public static int PuntosADescontar(int ganados, decimal totalQueAcumula, decimal devueltoAntes, decimal devueltoAhora)
    {
        if (ganados <= 0 || totalQueAcumula <= 0 || devueltoAhora <= 0)
        {
            return 0;
        }

        int Hasta(decimal devuelto) =>
            (int)Math.Round(ganados * Math.Clamp(devuelto / totalQueAcumula, 0, 1), MidpointRounding.AwayFromZero);
        return Math.Max(0, Hasta(devueltoAntes + devueltoAhora) - Hasta(devueltoAntes));
    }

    public void Validar()
    {
        if (MontoPorPunto is <= 0 or > 10_000_000)
        {
            throw new DominioException("El monto por punto debe ser mayor que cero.");
        }

        if (PuntosPorMonto is < 1 or > 10_000)
        {
            throw new DominioException("Los puntos ganados por monto deben estar entre 1 y 10,000.");
        }

        if (ValorPunto is < 0 or > 1_000_000)
        {
            throw new DominioException("El valor del punto no puede ser negativo.");
        }

        if (MinimoCanje is < 0 or > 1_000_000)
        {
            throw new DominioException("El mínimo para canjear no puede ser negativo.");
        }

        if (MesesVencimiento is < 0 or > 120)
        {
            throw new DominioException("Los meses de vencimiento deben estar entre 0 (no vencen) y 120.");
        }
    }

    /// <summary>
    /// Parte de un documento que acumula puntos (0 a 1): el total con ITBIS de las líneas que acumulan entre el
    /// total de todas. Los productos (o categorías) marcados "no acumula puntos" no cuentan.
    /// </summary>
    public static decimal Proporcion(decimal totalQueAcumula, decimal total) =>
        total <= 0 ? 0 : Math.Round(Math.Clamp(totalQueAcumula / total, 0, 1), 4);
}
