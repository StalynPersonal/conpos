using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Catalogo;

/// <param name="CantidadBase">Cantidad convertida a la unidad base (ej. 2 CAJAS de 50 = 100 UND).</param>
/// <param name="PrecioUnitarioBase">Precio por unidad base del escalón aplicado (con ITBIS).</param>
/// <param name="PrecioUnidadVendida">Precio por la unidad en que se vende (precio base × factor).</param>
/// <param name="Total">Cantidad × precio de la unidad vendida, redondeado a 2 decimales (con ITBIS).</param>
public sealed record ResultadoPrecio(
    decimal Cantidad,
    decimal CantidadBase,
    decimal PrecioUnitarioBase,
    decimal PrecioUnidadVendida,
    decimal Total,
    decimal BaseImponible,
    decimal Itbis,
    Guid ListaPrecioId,
    decimal CantidadMinimaAplicada,
    string? Etiqueta)
{
    /// <summary>Se aplicó un escalón por volumen (no el precio base de la lista).</summary>
    public bool EsPrecioPorVolumen => CantidadMinimaAplicada > 0;
}

/// <summary>
/// Regla de precios de ConPOS (servidor y caja usan la misma):
/// 1. Se convierte la cantidad a unidad base.
/// 2. En una lista se toma el escalón con la mayor cantidad mínima que no supere la cantidad base.
/// 3. Si el cliente tiene lista propia y esa lista tiene escalón aplicable, se usa; si no, la predeterminada.
/// </summary>
public static class CalculadoraPrecio
{
    public static ResultadoPrecio Calcular(
        Producto producto,
        decimal cantidad,
        Guid unidadId,
        bool unidadPermiteDecimales,
        Guid listaPredeterminadaId,
        Guid? listaClienteId = null,
        bool precioIncluyeItbis = true)
    {
        if (cantidad <= 0)
        {
            throw new DominioException("La cantidad debe ser mayor que cero.");
        }

        if (!unidadPermiteDecimales && cantidad != decimal.Truncate(cantidad))
        {
            throw new DominioException("Esta unidad no se vende en fracciones.");
        }

        var factor = producto.FactorDe(unidadId);
        var cantidadBase = cantidad * factor;

        var escalon = (listaClienteId is { } listaCliente ? EscalonAplicable(producto, listaCliente, cantidadBase) : null)
            ?? EscalonAplicable(producto, listaPredeterminadaId, cantidadBase)
            ?? throw new DominioException($"El producto {producto.Codigo} no tiene precio en la lista predeterminada.");

        // Modo "por fuera": el precio cargado es la base (sin ITBIS); se sube por la tasa para que
        // todos los montos del sistema (y el e-CF) sigan siendo con ITBIS, igual que en el modo "incluido".
        var precioEscalon = precioIncluyeItbis
            ? escalon.Precio
            : escalon.Precio * (1 + Itbis.Porcentaje(producto.TasaItbis) / 100m);

        var precioUnidadVendida = Montos.Redondear(precioEscalon * factor);

        // Por fuera: base de la línea (precio sin ITBIS × cantidad) redondeada y luego su ITBIS. Antes se redondeaba el
        // precio unitario con ITBIS y se multiplicaba, y el error crecía con la cantidad (1,000 × 0.85 + 18% daba
        // 1,000.00 en vez de 1,003.00). El precio unitario con ITBIS queda solo para mostrar.
        decimal total;
        if (precioIncluyeItbis)
        {
            total = Montos.Redondear(precioUnidadVendida * cantidad);
        }
        else
        {
            var baseLinea = Montos.Redondear(escalon.Precio * factor * cantidad);
            total = baseLinea + Montos.Redondear(baseLinea * Itbis.Porcentaje(producto.TasaItbis) / 100m);
        }
        var (baseImponible, itbis) = Itbis.Desglosar(total, producto.TasaItbis);

        return new ResultadoPrecio(
            cantidad, cantidadBase, precioEscalon, precioUnidadVendida, total, baseImponible, itbis,
            escalon.ListaPrecioId, escalon.CantidadMinima, escalon.Etiqueta);
    }

    private static PrecioProducto? EscalonAplicable(Producto producto, Guid listaId, decimal cantidadBase) =>
        producto.PreciosVigentes()
            .Where(p => p.ListaPrecioId == listaId && p.CantidadMinima <= cantidadBase)
            .MaxBy(p => p.CantidadMinima);
}
