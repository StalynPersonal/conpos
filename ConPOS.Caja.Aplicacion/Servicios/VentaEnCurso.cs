using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>
/// Venta que se está armando. Los precios se recalculan con la misma regla del servidor cada vez que
/// cambia la cantidad (el escalón por volumen puede cambiar), con la lista de precios del cliente si tiene.
/// Las líneas que vienen de una cotización con precio respetado mantienen el precio cotizado.
/// Los totales se calculan igual que <see cref="Venta"/>.
/// </summary>
public sealed class VentaEnCurso(ICatalogoLocal catalogo) : IVentaEnCurso
{
    private readonly List<LineaEnCurso> _lineas = [];

    public IReadOnlyList<LineaEnCurso> Lineas => _lineas;
    public ClienteVenta Cliente { get; private set; } = ClienteVenta.Consumidor;
    public TipoComprobanteFiscal TipoComprobante { get; private set; } = TipoComprobanteFiscal.Consumo;
    public ClienteCajaDto? ClienteRegistrado { get; private set; }
    public Guid? CotizacionId { get; private set; }
    public string? CotizacionNumero { get; private set; }
    public bool EstaVacia => _lineas.Count == 0;

    private Guid? ListaCliente => ClienteRegistrado?.ListaPrecioId;

    public TotalesVenta Totales
    {
        get
        {
            var desglose = Itbis.DesglosarDocumento(_lineas.Select(l => (l.Total, l.Producto.TasaItbis)));
            return new TotalesVenta(
                desglose.Sum(d => d.BaseImponible),
                _lineas.Sum(l => l.Descuento),
                desglose.Sum(d => d.Itbis),
                _lineas.Sum(l => l.Total),
                _lineas.Sum(l => l.Cantidad));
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

        var existente = _lineas.FindIndex(l => l.Producto.Id == producto.Id && l.Unidad.UnidadId == unidadId && !l.PrecioCotizado);
        var nuevaCantidad = existente >= 0 ? _lineas[existente].Cantidad + cantidad : cantidad;

        var precio = await CalcularAsync(producto.Id, nuevaCantidad, unidadId, cancellationToken);
        if (precio.Valor is null)
        {
            return ResultadoOperacion.Falla(precio.Error!);
        }

        if (existente >= 0)
        {
            _lineas[existente] = _lineas[existente] with { Cantidad = nuevaCantidad, Precio = precio.Valor };
        }
        else
        {
            _lineas.Add(new LineaEnCurso(Guid.CreateVersion7(), producto, unidad, cantidad, precio.Valor, 0, null));
        }

        Cambio?.Invoke();
        return ResultadoOperacion.Ok();
    }

    public async Task<ResultadoOperacion> CambiarCantidadAsync(Guid lineaId, decimal cantidad, CancellationToken cancellationToken)
    {
        var indice = _lineas.FindIndex(l => l.Id == lineaId);
        if (indice < 0)
        {
            return ResultadoOperacion.Falla("La línea ya no está en la venta.");
        }

        var linea = _lineas[indice];
        if (linea.PrecioCotizado)
        {
            _lineas[indice] = linea with { Cantidad = cantidad, Precio = PrecioFijo(linea.Producto, linea.Unidad, cantidad, linea.Precio.PrecioUnidadVendida, linea.Precio) };
            Cambio?.Invoke();
            return ResultadoOperacion.Ok();
        }

        var precio = await CalcularAsync(linea.Producto.Id, cantidad, linea.Unidad.UnidadId, cancellationToken);
        if (precio.Valor is null)
        {
            return ResultadoOperacion.Falla(precio.Error!);
        }

        _lineas[indice] = linea with { Cantidad = cantidad, Precio = precio.Valor };
        Cambio?.Invoke();
        return ResultadoOperacion.Ok();
    }

    public void Quitar(Guid lineaId)
    {
        if (_lineas.RemoveAll(l => l.Id == lineaId) > 0)
        {
            Cambio?.Invoke();
        }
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
        if (cambiaLista)
        {
            var resultado = await RecalcularPreciosAsync(cancellationToken);
            if (!resultado.Exitoso)
            {
                return resultado;
            }
        }

        Cambio?.Invoke();
        return ResultadoOperacion.Ok();
    }

    public async Task<ResultadoOperacion> CargarCotizacionAsync(
        Guid cotizacionId, string numero, IReadOnlyList<(ProductoVentaDto Producto, LineaCotizacionCajaDto Linea)> lineas, bool usarPreciosCotizados,
        CancellationToken cancellationToken)
    {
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
                nuevas.Add(new LineaEnCurso(Guid.CreateVersion7(), producto, unidad, linea.Cantidad,
                    PrecioFijo(producto, unidad, linea.Cantidad, linea.PrecioUnitario, null), linea.DescuentoPorcentaje, null, PrecioCotizado: true));
                continue;
            }

            var precio = await CalcularAsync(producto.Id, linea.Cantidad, unidad.UnidadId, cancellationToken);
            if (precio.Valor is null)
            {
                return ResultadoOperacion.Falla(precio.Error!);
            }

            nuevas.Add(new LineaEnCurso(Guid.CreateVersion7(), producto, unidad, linea.Cantidad, precio.Valor, linea.DescuentoPorcentaje, null));
        }

        _lineas.Clear();
        _lineas.AddRange(nuevas);
        CotizacionId = cotizacionId;
        CotizacionNumero = numero;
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
        Cambio?.Invoke();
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

            _lineas[i] = _lineas[i] with { Precio = precio.Valor };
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
