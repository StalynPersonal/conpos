using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>
/// Venta que se está armando. Los precios se recalculan con la misma regla del servidor cada vez que
/// cambia la cantidad (el escalón por volumen puede cambiar), con la lista de precios del cliente si tiene.
/// Las líneas que vienen de una cotización con precio respetado mantienen el precio cotizado.
/// Los totales se calculan igual que <see cref="Venta"/>.
/// Después de cada cambio se aplican las promociones con <see cref="MotorPromociones"/> (fase 15), también sin conexión:
/// primero las de línea y después, sobre lo que queda tras el descuento manual, la de monto de factura.
/// </summary>
public sealed class VentaEnCurso(ICatalogoLocal catalogo, TimeProvider reloj) : IVentaEnCurso
{
    /// <summary>Cada cuánto se vuelven a leer las promociones de la base local mientras se arma una venta.</summary>
    private static readonly TimeSpan VigenciaCache = TimeSpan.FromSeconds(30);

    private readonly List<LineaEnCurso> _lineas = [];
    private PromocionesCajaDto _promociones = PromocionesCajaDto.Ninguna;
    private DateTimeOffset _promocionesLeidas = DateTimeOffset.MinValue;

    public IReadOnlyList<LineaEnCurso> Lineas => _lineas;
    public ClienteVenta Cliente { get; private set; } = ClienteVenta.Consumidor;
    public TipoComprobanteFiscal TipoComprobante { get; private set; } = TipoComprobanteFiscal.Consumo;
    public ClienteCajaDto? ClienteRegistrado { get; private set; }
    public Guid? CotizacionId { get; private set; }
    public string? CotizacionNumero { get; private set; }
    public bool EstaVacia => _lineas.Count == 0;
    public Guid? PromocionFacturaId { get; private set; }
    public string? PromocionFacturaNombre { get; private set; }

    private Guid? ListaCliente => ClienteRegistrado?.ListaPrecioId;

    public TotalesVenta Totales
    {
        get
        {
            // Régimen especial (E44): la venta es exenta; cada línea se cobra por su base (ITBIS quitado),
            // igual que en Venta. Así el total en pantalla coincide con el que se registra.
            if (TipoComprobante == TipoComprobanteFiscal.RegimenesEspeciales)
            {
                decimal Base(decimal conItbis, TasaItbis tasa) => Itbis.Desglosar(conItbis, tasa).BaseImponible;
                var subtotal = _lineas.Sum(l => Base(l.Total, l.Producto.TasaItbis));
                return new TotalesVenta(
                    subtotal,
                    _lineas.Sum(l => Base(l.Importe, l.Producto.TasaItbis) - Base(l.Total, l.Producto.TasaItbis)),
                    0m,
                    subtotal,
                    _lineas.Sum(l => l.Cantidad),
                    _lineas.Sum(l => Base(l.Descuento - l.DescuentoManual, l.Producto.TasaItbis)));
            }

            var desglose = Itbis.DesglosarDocumento(_lineas.Select(l => (l.Total, l.Producto.TasaItbis)));
            return new TotalesVenta(
                desglose.Sum(d => d.BaseImponible),
                _lineas.Sum(l => l.Descuento),
                desglose.Sum(d => d.Itbis),
                _lineas.Sum(l => l.Total),
                _lineas.Sum(l => l.Cantidad),
                _lineas.Sum(l => l.Descuento - l.DescuentoManual));
        }
    }

    public event Action? Cambio;

    public async Task<ResultadoOperacion> AgregarAsync(ProductoVentaDto producto, decimal cantidad, Guid unidadId, CancellationToken cancellationToken)
    {
        var unidad = producto.Unidades.FirstOrDefault(u => u.UnidadId == unidadId);
        if (unidad is null)
        {
            return ResultadoOperacion.Falla("La unidad no corresponde al producto.");
        }

        await LeerPromocionesAsync(_lineas.Count == 0, cancellationToken);
        var existente = _lineas.FindIndex(l => l.Producto.Id == producto.Id && l.Unidad.UnidadId == unidadId && !l.PrecioCotizado);
        var nuevaCantidad = existente >= 0 ? _lineas[existente].Cantidad + cantidad : cantidad;

        var precio = await CalcularAsync(producto.Id, nuevaCantidad, unidadId, cancellationToken);
        if (precio.Valor is null)
        {
            return ResultadoOperacion.Falla(precio.Error!);
        }

        var detalle = await ImporteDetalleAsync(producto.Id, nuevaCantidad, unidadId, precio.Valor, cancellationToken);
        decimal? retirado = null;
        if (existente >= 0)
        {
            (_lineas[existente], retirado) = SinDescuentoSiSube(
                _lineas[existente], _lineas[existente] with { Cantidad = nuevaCantidad, Precio = precio.Valor, ImporteDetalle = detalle });
        }
        else
        {
            _lineas.Add(new LineaEnCurso(Guid.CreateVersion7(), producto, unidad, cantidad, precio.Valor, 0, null, ImporteDetalle: detalle));
        }

        AplicarPromociones();
        Cambio?.Invoke();
        return new ResultadoOperacion(true, null, retirado);
    }

    /// <summary>
    /// Un descuento autorizado con PIN vale para la cantidad que vio el supervisor. Si la cantidad sube, se quita
    /// y se devuelve su porcentaje para volver a pedir el PIN. Bajar la cantidad no lo afecta.
    /// </summary>
    private static (LineaEnCurso Linea, decimal? Retirado) SinDescuentoSiSube(LineaEnCurso anterior, LineaEnCurso nueva) =>
        nueva.Cantidad > anterior.Cantidad && anterior.DescuentoPorcentaje > 0 && anterior.AutorizadoPor is not null
            ? (nueva with { DescuentoPorcentaje = 0, AutorizadoPor = null }, anterior.DescuentoPorcentaje)
            : (nueva, null);

    public async Task<ResultadoOperacion> CambiarCantidadAsync(Guid lineaId, decimal cantidad, CancellationToken cancellationToken)
    {
        var indice = _lineas.FindIndex(l => l.Id == lineaId);
        if (indice < 0)
        {
            return ResultadoOperacion.Falla("La línea ya no está en la venta.");
        }

        await LeerPromocionesAsync(false, cancellationToken);
        var linea = _lineas[indice];
        decimal? retirado;
        if (linea.PrecioCotizado)
        {
            (_lineas[indice], retirado) = SinDescuentoSiSube(
                linea, linea with { Cantidad = cantidad, Precio = PrecioFijo(linea.Producto, linea.Unidad, cantidad, linea.Precio.PrecioUnidadVendida, linea.Precio) });
            AplicarPromociones();
            Cambio?.Invoke();
            return new ResultadoOperacion(true, null, retirado);
        }

        var precio = await CalcularAsync(linea.Producto.Id, cantidad, linea.Unidad.UnidadId, cancellationToken);
        if (precio.Valor is null)
        {
            return ResultadoOperacion.Falla(precio.Error!);
        }

        (_lineas[indice], retirado) = SinDescuentoSiSube(linea, linea with
        {
            Cantidad = cantidad, Precio = precio.Valor,
            ImporteDetalle = await ImporteDetalleAsync(linea.Producto.Id, cantidad, linea.Unidad.UnidadId, precio.Valor, cancellationToken),
        });
        AplicarPromociones();
        Cambio?.Invoke();
        return new ResultadoOperacion(true, null, retirado);
    }

    public void Quitar(Guid lineaId)
    {
        if (_lineas.RemoveAll(l => l.Id == lineaId) > 0)
        {
            AplicarPromociones();
            Cambio?.Invoke();
        }
    }

    public decimal BaseDescuentoSinItbis(Guid? lineaId)
    {
        // Base sobre la que el descuento manual opera (importe menos la promoción de línea), antes del
        // descuento manual, expresada sin ITBIS. El % es lineal, así que monto = base × % / 100.
        var seleccion = _lineas.Where(l => lineaId is null || l.Id == lineaId).ToList();
        if (seleccion.Count == 0)
        {
            return 0m;
        }

        if (TipoComprobante == TipoComprobanteFiscal.RegimenesEspeciales)
        {
            return seleccion.Sum(l => Itbis.Desglosar(l.Importe - l.DescuentoPromocion, l.Producto.TasaItbis).BaseImponible);
        }

        return Itbis.DesglosarDocumento(seleccion.Select(l => (l.Importe - l.DescuentoPromocion, l.Producto.TasaItbis)))
            .Sum(d => d.BaseImponible);
    }

    public void AplicarDescuento(Guid? lineaId, decimal porcentaje, string? autorizadoPor)
    {
        if (porcentaje is < 0 or > 100)
        {
            throw new DominioException("El descuento debe estar entre 0% y 100%.");
        }

        for (var i = 0; i < _lineas.Count; i++)
        {
            if (lineaId is null || _lineas[i].Id == lineaId)
            {
                _lineas[i] = _lineas[i] with { DescuentoPorcentaje = porcentaje, AutorizadoPor = porcentaje > 0 ? autorizadoPor : null };
            }
        }

        AplicarPromociones();
        Cambio?.Invoke();
    }

    public ResultadoOperacion EstablecerCliente(string? nombre, string? documento, TipoComprobanteFiscal tipo)
    {
        try
        {
            var normalizado = Venta.NormalizarDocumento(documento);
            if (tipo != TipoComprobanteFiscal.Consumo && normalizado is null)
            {
                return ResultadoOperacion.Falla($"El comprobante {TiposComprobante.Codigo(tipo)} requiere el RNC o la cédula del cliente.");
            }

            var teniaLista = ListaCliente is not null;
            Cliente = new ClienteVenta(string.IsNullOrWhiteSpace(nombre) ? ClienteVenta.ConsumidorFinal : nombre.Trim(), normalizado);
            TipoComprobante = tipo;
            ClienteRegistrado = null;
            if (teniaLista)
            {
                // Sin la lista del cliente anterior, los precios vuelven a la lista predeterminada (fuera del
                // contexto de la interfaz para no bloquearlo).
                var resultado = Task.Run(() => RecalcularPreciosAsync(CancellationToken.None)).GetAwaiter().GetResult();
                if (!resultado.Exitoso)
                {
                    return resultado;
                }
            }

            AplicarPromociones();
            Cambio?.Invoke();
            return ResultadoOperacion.Ok();
        }
        catch (DominioException ex)
        {
            return ResultadoOperacion.Falla(ex.Message);
        }
    }

    public async Task<ResultadoOperacion> EstablecerClienteRegistradoAsync(ClienteCajaDto cliente, TipoComprobanteFiscal tipo, CancellationToken cancellationToken)
    {
        if (tipo != TipoComprobanteFiscal.Consumo && cliente.Documento is null)
        {
            return ResultadoOperacion.Falla($"El comprobante {TiposComprobante.Codigo(tipo)} requiere el RNC o la cédula del cliente.");
        }

        var cambiaLista = cliente.ListaPrecioId != ListaCliente;
        Cliente = new ClienteVenta(cliente.Nombre, cliente.Documento);
        TipoComprobante = tipo;
        ClienteRegistrado = cliente;
        await LeerPromocionesAsync(false, cancellationToken);
        if (cambiaLista)
        {
            var resultado = await RecalcularPreciosAsync(cancellationToken);
            if (!resultado.Exitoso)
            {
                return resultado;
            }
        }

        AplicarPromociones();
        Cambio?.Invoke();
        return ResultadoOperacion.Ok();
    }

    public async Task<ResultadoOperacion> CargarCotizacionAsync(
        Guid cotizacionId, string numero, IReadOnlyList<(ProductoVentaDto Producto, LineaCotizacionCajaDto Linea)> lineas, bool usarPreciosCotizados,
        CancellationToken cancellationToken)
    {
        await LeerPromocionesAsync(true, cancellationToken);
        var nuevas = new List<LineaEnCurso>();
        foreach (var (producto, linea) in lineas)
        {
            var unidad = producto.Unidades.FirstOrDefault(u => u.UnidadId == linea.UnidadId) ?? producto.Unidades.FirstOrDefault(u => u.Codigo == linea.Unidad);
            if (unidad is null)
            {
                return ResultadoOperacion.Falla($"La unidad {linea.Unidad} de \"{linea.Descripcion}\" ya no existe en el catálogo.");
            }

            if (usarPreciosCotizados)
            {
                // D8: se respeta el precio cotizado y la oferta con la que se cotizó, aunque ya haya vencido.
                nuevas.Add(new LineaEnCurso(Guid.CreateVersion7(), producto, unidad, linea.Cantidad,
                    PrecioFijo(producto, unidad, linea.Cantidad, linea.PrecioUnitario, null), linea.DescuentoPorcentaje, null, PrecioCotizado: true,
                    PromocionNombre: linea.DescuentoPromocion > 0 ? linea.PromocionNombre : null,
                    DescuentoCotizadoPorUnidad: linea.DescuentoPromocion / linea.Cantidad));
                continue;
            }

            var precio = await CalcularAsync(producto.Id, linea.Cantidad, unidad.UnidadId, cancellationToken);
            if (precio.Valor is null)
            {
                return ResultadoOperacion.Falla(precio.Error!);
            }

            nuevas.Add(new LineaEnCurso(Guid.CreateVersion7(), producto, unidad, linea.Cantidad, precio.Valor, linea.DescuentoPorcentaje, null,
                ImporteDetalle: await ImporteDetalleAsync(producto.Id, linea.Cantidad, unidad.UnidadId, precio.Valor, cancellationToken)));
        }

        _lineas.Clear();
        _lineas.AddRange(nuevas);
        CotizacionId = cotizacionId;
        CotizacionNumero = numero;
        AplicarPromociones();
        Cambio?.Invoke();
        return ResultadoOperacion.Ok();
    }

    public void Limpiar()
    {
        _lineas.Clear();
        Cliente = ClienteVenta.Consumidor;
        TipoComprobante = TipoComprobanteFiscal.Consumo;
        ClienteRegistrado = null;
        CotizacionId = null;
        CotizacionNumero = null;
        PromocionFacturaId = null;
        PromocionFacturaNombre = null;
        Cambio?.Invoke();
    }

    /// <summary>
    /// Aplica las promociones a toda la venta (D1: la mejor por línea, sin acumular; luego una por monto de factura).
    /// Las líneas con precio cotizado no reciben promociones nuevas: ya traen la de la cotización en su precio.
    /// </summary>
    private void AplicarPromociones()
    {
        var promociones = _promociones;
        var contexto = new ContextoPromociones(reloj.GetUtcNow(), promociones.ListaPredeterminadaId, promociones.SucursalId, promociones.PrecioIncluyeItbis);
        var deLinea = MotorPromociones.AplicarALineas(
                _lineas.Select(l => new LineaPromocionable(l.Id, l.Producto.Id, l.Producto.CategoriaId, l.Producto.MarcaId, l.Precio.CantidadBase,
                    l.Importe, Lista(l), l.ImporteDetalle, l.PrecioCotizado, l.Producto.TasaItbis)).ToList(),
                promociones.Promociones, contexto)
            .ToDictionary(d => d.LineaId);

        for (var i = 0; i < _lineas.Count; i++)
        {
            var linea = _lineas[i];
            _lineas[i] = deLinea.TryGetValue(linea.Id, out var promocion)
                ? linea with { DescuentoPromocion = promocion.Descuento, PromocionId = promocion.PromocionId, PromocionNombre = promocion.Nombre, DescuentoFactura = 0 }
                : linea with
                {
                    // La oferta cotizada se conserva (proporcional a la cantidad); no tiene promoción vigente detrás.
                    DescuentoPromocion = Math.Min(Montos.Redondear(linea.DescuentoCotizadoPorUnidad * linea.Cantidad), linea.Importe),
                    PromocionId = null, DescuentoFactura = 0,
                    PromocionNombre = linea.DescuentoCotizadoPorUnidad > 0 ? linea.PromocionNombre : null,
                };
        }

        var factura = MotorPromociones.AplicarAFactura(
            _lineas.Select(l => new LineaNeta(l.Id, l.Producto.Id, l.Producto.CategoriaId, l.Producto.MarcaId, l.NetoSinFactura, Lista(l), l.PrecioCotizado)).ToList(),
            promociones.Promociones, contexto);
        PromocionFacturaId = factura?.PromocionId;
        PromocionFacturaNombre = factura?.Nombre;
        if (factura is not null)
        {
            for (var i = 0; i < _lineas.Count; i++)
            {
                _lineas[i] = _lineas[i] with { DescuentoFactura = factura.PorLinea.GetValueOrDefault(_lineas[i].Id) };
            }
        }

        static Guid? Lista(LineaEnCurso l) => l.Precio.ListaPrecioId == Guid.Empty ? null : l.Precio.ListaPrecioId;
    }

    /// <summary>Relee las promociones de la base local al empezar una venta o si la copia tiene más de 30 segundos.</summary>
    private async Task LeerPromocionesAsync(bool forzar, CancellationToken cancellationToken)
    {
        var ahora = reloj.GetUtcNow();
        if (forzar || ahora - _promocionesLeidas > VigenciaCache)
        {
            _promociones = await catalogo.ObtenerPromocionesAsync(cancellationToken);
            _promocionesLeidas = ahora;
        }
    }

    /// <summary>D2: con la lista propia del cliente, el importe con Detalle para comparar con la oferta.</summary>
    private async Task<decimal?> ImporteDetalleAsync(Guid productoId, decimal cantidad, Guid unidadId, ResultadoPrecio precio, CancellationToken cancellationToken)
    {
        if (ListaCliente is null || precio.ListaPrecioId == _promociones.ListaPredeterminadaId || _promociones.Promociones.Count == 0)
        {
            return null;
        }

        try
        {
            return (await catalogo.CalcularPrecioAsync(productoId, cantidad, unidadId, null, cancellationToken)).Total;
        }
        catch (DominioException)
        {
            return null;
        }
    }

    /// <summary>Precio fijo (cotizado): se respeta el precio de la unidad y se recalcula el importe.</summary>
    private static ResultadoPrecio PrecioFijo(ProductoVentaDto producto, UnidadVentaDto unidad, decimal cantidad, decimal precioUnidad, ResultadoPrecio? anterior)
    {
        var total = Montos.Redondear(precioUnidad * cantidad);
        var (baseImponible, itbis) = Itbis.Desglosar(total, producto.TasaItbis);
        return new ResultadoPrecio(cantidad, cantidad * unidad.Factor, unidad.Factor == 0 ? precioUnidad : precioUnidad / unidad.Factor, precioUnidad,
            total, baseImponible, itbis, anterior?.ListaPrecioId ?? Guid.Empty, 0, "Cotizado");
    }

    private async Task<ResultadoOperacion> RecalcularPreciosAsync(CancellationToken cancellationToken)
    {
        for (var i = 0; i < _lineas.Count; i++)
        {
            if (_lineas[i].PrecioCotizado)
            {
                continue;
            }

            var precio = await CalcularAsync(_lineas[i].Producto.Id, _lineas[i].Cantidad, _lineas[i].Unidad.UnidadId, cancellationToken);
            if (precio.Valor is null)
            {
                return ResultadoOperacion.Falla(precio.Error!);
            }

            _lineas[i] = _lineas[i] with
            {
                Precio = precio.Valor,
                ImporteDetalle = await ImporteDetalleAsync(_lineas[i].Producto.Id, _lineas[i].Cantidad, _lineas[i].Unidad.UnidadId, precio.Valor, cancellationToken),
            };
        }

        return ResultadoOperacion.Ok();
    }

    private async Task<Resultado<ResultadoPrecio>> CalcularAsync(Guid productoId, decimal cantidad, Guid unidadId, CancellationToken cancellationToken)
    {
        try
        {
            return Resultado<ResultadoPrecio>.Ok(await catalogo.CalcularPrecioAsync(productoId, cantidad, unidadId, ListaCliente, cancellationToken));
        }
        catch (DominioException ex)
        {
            return Resultado<ResultadoPrecio>.Falla(ex.Message);
        }
    }
}
