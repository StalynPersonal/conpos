using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Verifica los descuentos de promoción de una venta que llega de una caja (fases 15 y siguientes), con el mismo motor que
/// usó la caja:
/// - Todo descuento de promoción viene de una promoción que el servidor conoce (salvo la oferta respetada de una
///   cotización, D8, que no tiene promoción vigente detrás).
/// - Si la promoción no cambió desde la hora de la venta, se recalcula: tenía que estar vigente a esa hora y en la
///   sucursal de la caja, y lo que la caja descontó con ella no puede superar lo que da esa promoción sola sobre la venta.
/// - Si la promoción cambió después de la venta (se editó o desactivó), se acepta lo que la caja tenía vigente: pudo vender
///   sin conexión con la versión anterior (D9). Los montos igual los acota el dominio (no superan el importe).
/// </summary>
public sealed class VerificadorPromociones(
    IPromocionRepository promociones, IProductoRepository productos, IListaPrecioRepository listas, IEmpresaRepository empresas)
{
    /// <summary>Tolerancia por redondeo (un centavo por línea).</summary>
    private const decimal Centavo = 0.01m;

    public async Task VerificarAsync(Venta venta, Guid sucursalId, CancellationToken cancellationToken)
    {
        var conDescuento = venta.Lineas.Where(l => l.DescuentoPromocion > 0).ToList();
        if (conDescuento.Any(l => l.PromocionId is null && venta.CotizacionId is null))
        {
            throw new DominioException("La venta tiene un descuento de promoción sin la promoción que lo dio.");
        }

        var hayFactura = venta.Lineas.Any(l => l.DescuentoFactura > 0);
        if (hayFactura && venta.PromocionFacturaId is null)
        {
            throw new DominioException("La venta tiene un descuento por monto de factura sin la promoción que lo dio.");
        }

        var ids = conDescuento.Where(l => l.PromocionId is not null).Select(l => l.PromocionId!.Value).ToList();
        if (hayFactura)
        {
            ids.Add(venta.PromocionFacturaId!.Value);
        }

        if (ids.Count == 0)
        {
            return;
        }

        var conocidas = new Dictionary<Guid, Promocion>();
        foreach (var id in ids.Distinct())
        {
            conocidas[id] = await promociones.ObtenerAsync(id, cancellationToken)
                ?? throw new DominioException($"La venta tiene un descuento de una promoción que no existe en el servidor ({id}).");
        }

        // Solo se recalculan las que no cambiaron desde la venta.
        var verificables = conocidas.Values.Where(p => (p.ModificadoEn ?? p.CreadoEn) <= venta.Fecha).ToList();
        if (verificables.Count == 0)
        {
            return;
        }

        var predeterminada = (await listas.ObtenerPredeterminadaAsync(cancellationToken))?.Id ?? Guid.Empty;
        var incluyeItbis = (await empresas.ObtenerAsync(cancellationToken))?.PrecioIncluyeItbis ?? true;
        var contexto = new ContextoPromociones(venta.Fecha, predeterminada, sucursalId, incluyeItbis);
        foreach (var p in verificables.Where(p => !p.EstaVigente(venta.Fecha, sucursalId)))
        {
            throw new DominioException($"La promoción \"{p.Nombre}\" no estaba vigente a la hora de la venta {venta.NumeroTexto}.");
        }

        var lineas = new List<LineaPromocionable>();
        var netas = new List<LineaNeta>();
        foreach (var l in venta.Lineas)
        {
            var producto = await productos.ObtenerPorIdAsync(l.ProductoId, cancellationToken)
                ?? throw new DominioException("Un producto de la venta no existe.");
            var cotizada = l.DescuentoPromocion > 0 && l.PromocionId is null;
            decimal? detalle = null;
            if (l.ListaPrecioId is { } lista && lista != predeterminada && !cotizada)
            {
                try
                {
                    detalle = CalculadoraPrecio.Calcular(producto, l.Cantidad, l.UnidadId, true, predeterminada, null, incluyeItbis).Total;
                }
                catch (DominioException)
                {
                    detalle = null;
                }
            }

            lineas.Add(new LineaPromocionable(l.Id, producto.Id, producto.CategoriaId, producto.MarcaId, l.CantidadBase, l.Importe, l.ListaPrecioId,
                detalle, cotizada, producto.TasaItbis));
            netas.Add(new LineaNeta(l.Id, producto.Id, producto.CategoriaId, producto.MarcaId, l.Importe - l.DescuentoPromocion - l.DescuentoManual,
                l.ListaPrecioId, cotizada));
        }

        foreach (var p in verificables.Where(p => p.Tipo != TipoPromocion.MontoFactura))
        {
            var cobrado = conDescuento.Where(l => l.PromocionId == p.Id).ToList();
            var maximo = MotorPromociones.AplicarALineas(lineas, [p], contexto).Sum(d => d.Descuento);
            if (cobrado.Sum(l => l.DescuentoPromocion) > maximo + Centavo * cobrado.Count)
            {
                throw new DominioException(
                    $"El descuento de \"{p.Nombre}\" en la venta {venta.NumeroTexto} ({cobrado.Sum(l => l.DescuentoPromocion):N2}) supera lo que da la promoción ({maximo:N2}).");
            }
        }

        if (hayFactura && verificables.FirstOrDefault(p => p.Id == venta.PromocionFacturaId) is { } deFactura)
        {
            var cobrado = venta.Lineas.Sum(l => l.DescuentoFactura);
            var maximo = MotorPromociones.AplicarAFactura(netas, [deFactura], contexto)?.Total ?? 0;
            if (cobrado > maximo + Centavo * venta.Lineas.Count)
            {
                throw new DominioException(
                    $"El descuento de \"{deFactura.Nombre}\" en la venta {venta.NumeroTexto} ({cobrado:N2}) supera lo que da la promoción ({maximo:N2}).");
            }
        }
    }
}
