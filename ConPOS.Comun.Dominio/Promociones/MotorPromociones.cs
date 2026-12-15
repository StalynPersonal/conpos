using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Promociones;

/// <param name="Importe">Total de la línea con el precio de lista aplicado (con ITBIS, antes de descuentos).</param>
/// <param name="ListaPrecioId">Lista con la que se calculó el importe (la del cliente o la predeterminada).</param>
/// <param name="ImporteDetalle">Importe con la lista predeterminada cuando la línea se calculó con otra lista (cliente con
/// lista propia). Sirve para comparar: el cliente paga el menor entre su lista y la oferta de Detalle.</param>
/// <param name="PrecioFijo">Precio respetado de una cotización: no le aplican promociones.</param>
/// <param name="TasaItbis">Tasa de ITBIS del producto. Solo se usa cuando la empresa factura el ITBIS por fuera, para
/// llevar el precio de oferta (capturado sin ITBIS) a la misma base que <paramref name="Importe"/> (con ITBIS).</param>
public sealed record LineaPromocionable(
    Guid LineaId, Guid ProductoId, Guid CategoriaId, Guid? MarcaId, decimal CantidadBase, decimal Importe, Guid? ListaPrecioId,
    decimal? ImporteDetalle = null, bool PrecioFijo = false, TasaItbis TasaItbis = TasaItbis.Exento);

/// <param name="Momento">Hora de la venta (se evalúa en hora dominicana).</param>
/// <param name="PrecioIncluyeItbis">Si la empresa factura con el ITBIS incluido en el precio. Cuando es false (ITBIS por
/// fuera) los precios de oferta se capturan sin ITBIS y el motor les suma el impuesto antes de comparar con el importe.</param>
public sealed record ContextoPromociones(
    DateTimeOffset Momento, Guid ListaPredeterminadaId, Guid? SucursalId, bool PrecioIncluyeItbis = true);

/// <summary>Descuento de una promoción de línea sobre el importe de la línea.</summary>
public sealed record DescuentoPromocionLinea(Guid LineaId, decimal Descuento, Guid PromocionId, string Nombre);

/// <param name="Neto">Total de la línea después de la promoción de línea y del descuento manual.</param>
public sealed record LineaNeta(Guid LineaId, Guid ProductoId, Guid CategoriaId, Guid? MarcaId, decimal Neto, Guid? ListaPrecioId, bool PrecioFijo = false);

/// <summary>Promoción por monto de factura y su descuento repartido entre las líneas (para que el ITBIS de cada una cuadre).</summary>
public sealed record DescuentoFactura(Guid PromocionId, string Nombre, decimal Total, IReadOnlyDictionary<Guid, decimal> PorLinea);

/// <summary>
/// Aplica las promociones a una venta (fase 15). Es una función pura: la usan la caja (también sin conexión) y el servidor.
/// Reglas:
/// - D1: las promociones de línea no se acumulan; se elige siempre la que más ahorra al cliente (a igualdad, la de mayor
///   prioridad). Encima puede aplicar UNA promoción por monto de factura.
/// - D2: si el cliente tiene lista propia, paga el menor entre su lista y la oferta (que por defecto es sobre Detalle).
/// - D4: en "lleve N, pague M" y en paquetes con productos de distinto precio se rebaja la unidad más barata.
/// - Montos redondeados a 2 decimales; al repartir, la última parte absorbe el residuo (los centavos siempre cuadran).
/// </summary>
public static class MotorPromociones
{
    private sealed class Candidato(Promocion promocion)
    {
        public Promocion Promocion { get; } = promocion;
        public Dictionary<Guid, decimal> Descuentos { get; } = [];
        public HashSet<Guid> Ocupa { get; } = [];
        public decimal Total => Descuentos.Values.Sum();
    }

    private sealed record Aplicable(LineaPromocionable Linea, decimal Base)
    {
        /// <summary>Precio por unidad base según el importe sobre el que se calcula la oferta.</summary>
        public decimal Unitario => Base / Linea.CantidadBase;

        /// <summary>Descuento sobre el importe real de la línea si con la oferta queda en <paramref name="totalConOferta"/>.</summary>
        public decimal DescuentoPara(decimal totalConOferta) => Linea.Importe - totalConOferta;
    }

    public static IReadOnlyList<DescuentoPromocionLinea> AplicarALineas(
        IReadOnlyList<LineaPromocionable> lineas, IEnumerable<Promocion> promociones, ContextoPromociones contexto)
    {
        var libres = lineas.Where(l => !l.PrecioFijo && l.CantidadBase > 0 && l.Importe > 0).ToList();
        var pendientes = promociones
            .Where(p => p.Tipo != TipoPromocion.MontoFactura && p.EstaVigente(contexto.Momento, contexto.SucursalId))
            .Select(p => Evaluar(p, libres, contexto))
            .OfType<Candidato>()
            .Where(c => c.Total > 0)
            .ToList();

        var ocupadas = new HashSet<Guid>();
        var resultado = new List<DescuentoPromocionLinea>();
        while (pendientes.Count > 0)
        {
            var mejor = pendientes
                .OrderByDescending(c => c.Total).ThenByDescending(c => c.Promocion.Prioridad)
                .ThenBy(c => c.Promocion.Nombre, StringComparer.Ordinal).ThenBy(c => c.Promocion.Id)
                .First();
            pendientes.Remove(mejor);

            if (mejor.Ocupa.Overlaps(ocupadas))
            {
                // Otra promoción mejor ya tomó alguna de sus líneas: se recalcula solo con las que quedan libres.
                if (Evaluar(mejor.Promocion, libres.Where(l => !ocupadas.Contains(l.LineaId)).ToList(), contexto) is { Total: > 0 } recalculado)
                {
                    pendientes.Add(recalculado);
                }

                continue;
            }

            ocupadas.UnionWith(mejor.Ocupa);
            resultado.AddRange(mejor.Descuentos.Where(d => d.Value > 0)
                .Select(d => new DescuentoPromocionLinea(d.Key, d.Value, mejor.Promocion.Id, mejor.Promocion.Nombre)));
        }

        return resultado;
    }

    public static DescuentoFactura? AplicarAFactura(IReadOnlyList<LineaNeta> lineas, IEnumerable<Promocion> promociones, ContextoPromociones contexto)
    {
        (Promocion Promocion, decimal Descuento, List<LineaNeta> Lineas)? mejor = null;
        foreach (var p in promociones.Where(p => p.Tipo == TipoPromocion.MontoFactura && p.EstaVigente(contexto.Momento, contexto.SucursalId)))
        {
            var elegibles = lineas
                .Where(l => !l.PrecioFijo && l.Neto > 0 && AplicaALista(p, l.ListaPrecioId, contexto) && p.Incluye(l.ProductoId, l.CategoriaId, l.MarcaId))
                .ToList();
            var suma = elegibles.Sum(l => l.Neto);
            if (suma < p.MontoMinimo)
            {
                continue;
            }

            var descuento = p.Porcentaje is { } porcentaje ? Montos.Redondear(suma * porcentaje / 100m) : Math.Min(p.DescuentoMonto!.Value, suma);
            if (descuento > 0 && (mejor is null || descuento > mejor.Value.Descuento || (descuento == mejor.Value.Descuento && p.Prioridad > mejor.Value.Promocion.Prioridad)))
            {
                mejor = (p, descuento, elegibles);
            }
        }

        if (mejor is not { } elegido)
        {
            return null;
        }

        var partes = Repartir(elegido.Descuento, elegido.Lineas.Select(l => l.Neto).ToList());
        return new DescuentoFactura(elegido.Promocion.Id, elegido.Promocion.Nombre, elegido.Descuento,
            elegido.Lineas.Select((l, i) => (l.LineaId, partes[i])).ToDictionary(x => x.LineaId, x => x.Item2));
    }

    // ---------------------------------------------------------------- Evaluación de una promoción

    private static Candidato? Evaluar(Promocion p, IReadOnlyList<LineaPromocionable> lineas, ContextoPromociones contexto)
    {
        var aplicables = lineas
            .Where(l => p.Incluye(l.ProductoId, l.CategoriaId, l.MarcaId))
            .Select(l => Base(p, l, contexto) is { } baseOferta ? new Aplicable(l, baseOferta) : null)
            .OfType<Aplicable>()
            .ToList();
        if (aplicables.Count == 0)
        {
            return null;
        }

        var candidato = new Candidato(p);
        var restante = p.TopePorVenta ?? decimal.MaxValue;
        switch (p.Tipo)
        {
            case TipoPromocion.PrecioEspecial:
                foreach (var a in aplicables)
                {
                    var precio = PrecioOferta(
                        p.Reglas.First(r => !r.Excluir && r.Alcance == AlcancePromocion.Producto && r.ReferenciaId == a.Linea.ProductoId).Precio!.Value,
                        a.Linea.TasaItbis, contexto);
                    var cantidad = Math.Min(a.Linea.CantidadBase, restante);
                    restante -= cantidad;
                    Agregar(candidato, a, Montos.Redondear(precio * cantidad + a.Unitario * (a.Linea.CantidadBase - cantidad)));
                }

                break;

            case TipoPromocion.Porcentaje:
                foreach (var a in aplicables)
                {
                    var cantidad = Math.Min(a.Linea.CantidadBase, restante);
                    restante -= cantidad;
                    Agregar(candidato, a, a.Base - Montos.Redondear(a.Unitario * cantidad * p.Porcentaje!.Value / 100m));
                }

                break;

            case TipoPromocion.SegundaUnidad:
                foreach (var a in aplicables)
                {
                    var rebajadas = Math.Min(Math.Floor(Math.Floor(a.Linea.CantidadBase) / p.LleveN!.Value), restante);
                    restante -= rebajadas;
                    Agregar(candidato, a, a.Base - Montos.Redondear(a.Unitario * rebajadas * p.Porcentaje!.Value / 100m));
                }

                break;

            case TipoPromocion.LleveNPagueM:
            {
                var unidades = aplicables.Sum(a => Math.Floor(a.Linea.CantidadBase));
                var gratis = Math.Min(Math.Floor(unidades / p.LleveN!.Value) * (p.LleveN.Value - p.PagueM!.Value), restante);
                if (gratis <= 0)
                {
                    return null;
                }

                // D4: las unidades gratis son las más baratas (a igual precio, en el orden de la venta).
                foreach (var a in aplicables.Select((a, orden) => (a, orden)).OrderBy(x => x.a.Unitario).ThenBy(x => x.orden).Select(x => x.a))
                {
                    var deEsta = Math.Min(Math.Floor(a.Linea.CantidadBase), gratis);
                    gratis -= deEsta;
                    Agregar(candidato, a, a.Base - Montos.Redondear(a.Unitario * deEsta));
                }

                break;
            }

            case TipoPromocion.Paquete:
            {
                var reglas = p.Reglas.Where(r => !r.Excluir).ToList();
                var porRegla = reglas.Select(r => (Regla: r, Lineas: aplicables.Where(a => a.Linea.ProductoId == r.ReferenciaId).ToList())).ToList();
                if (porRegla.Any(x => x.Lineas.Sum(a => a.Linea.CantidadBase) < x.Regla.Cantidad))
                {
                    return null;
                }

                var paquetes = Math.Min(porRegla.Min(x => Math.Floor(x.Lineas.Sum(a => a.Linea.CantidadBase) / x.Regla.Cantidad)), restante);
                var normales = porRegla.Select(x => x.Regla.Cantidad * x.Lineas.Sum(a => a.Base) / x.Lineas.Sum(a => a.Linea.CantidadBase)).ToList();
                // El precio del paquete es uno solo para varios productos; si el ITBIS va por fuera se grava con la tasa del primer producto.
                var precioPaquete = PrecioOferta(p.PrecioPaquete!.Value, porRegla.SelectMany(x => x.Lineas).First().Linea.TasaItbis, contexto);
                var ahorro = Montos.Redondear(paquetes * (normales.Sum() - precioPaquete));
                if (paquetes <= 0 || ahorro <= 0)
                {
                    return null;
                }

                var porProducto = Repartir(ahorro, normales);
                for (var i = 0; i < porRegla.Count; i++)
                {
                    var partes = Repartir(porProducto[i], porRegla[i].Lineas.Select(a => a.Base).ToList());
                    for (var j = 0; j < porRegla[i].Lineas.Count; j++)
                    {
                        var a = porRegla[i].Lineas[j];
                        Agregar(candidato, a, a.Base - partes[j]);
                    }
                }

                break;
            }
        }

        return candidato;
    }

    /// <summary>La línea queda tomada por la promoción; descuenta solo si con la oferta paga menos que con su precio real.</summary>
    private static void Agregar(Candidato candidato, Aplicable a, decimal totalConOferta)
    {
        candidato.Ocupa.Add(a.Linea.LineaId);
        var descuento = a.DescuentoPara(totalConOferta);
        if (descuento > 0)
        {
            candidato.Descuentos[a.Linea.LineaId] = Math.Min(descuento, a.Linea.Importe);
        }
    }

    /// <summary>Importe sobre el que se calcula la oferta para esta línea, o null si la promoción no aplica a su lista (D2).</summary>
    private static decimal? Base(Promocion p, LineaPromocionable l, ContextoPromociones contexto)
    {
        if (l.ListaPrecioId is { } lista && AplicaALista(p, lista, contexto))
        {
            return l.Importe;
        }

        return l.ImporteDetalle is { } detalle && AplicaALista(p, contexto.ListaPredeterminadaId, contexto) ? detalle : null;
    }

    /// <summary>
    /// Precio de oferta en la misma base que el importe de la línea (con ITBIS). Si la empresa factura el ITBIS por
    /// fuera, el precio se captura sin ITBIS, así que se le suma el impuesto antes de compararlo con el importe.
    /// Sin redondear: se redondea después de multiplicar por la cantidad (si no, el error crece con la cantidad).
    /// </summary>
    private static decimal PrecioOferta(decimal precio, TasaItbis tasa, ContextoPromociones contexto) =>
        contexto.PrecioIncluyeItbis ? precio : precio * (1 + Itbis.Porcentaje(tasa) / 100m);

    private static bool AplicaALista(Promocion p, Guid? lista, ContextoPromociones contexto) =>
        lista is { } id && (p.ListasPrecio.Count == 0 ? id == contexto.ListaPredeterminadaId : p.ListasPrecio.Contains(id));

    /// <summary>Reparte un monto en proporción a los pesos, redondeado; la última parte absorbe el residuo.</summary>
    private static List<decimal> Repartir(decimal total, IReadOnlyList<decimal> pesos)
    {
        var suma = pesos.Sum();
        var partes = new List<decimal>(pesos.Count);
        for (var i = 0; i < pesos.Count - 1; i++)
        {
            partes.Add(suma == 0 ? 0 : Montos.Redondear(total * pesos[i] / suma));
        }

        partes.Add(total - partes.Sum());
        return partes;
    }
}
