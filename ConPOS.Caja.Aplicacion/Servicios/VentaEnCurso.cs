using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>
/// Venta que se está armando. Los precios se recalculan con la misma regla del servidor cada vez que
/// cambia la cantidad (el escalón por volumen puede cambiar). Los totales se calculan igual que <see cref="Venta"/>.
/// </summary>
public sealed class VentaEnCurso(ICatalogoLocal catalogo) : IVentaEnCurso
{
    private readonly List<LineaEnCurso> _lineas = [];

    public IReadOnlyList<LineaEnCurso> Lineas => _lineas;
    public ClienteVenta Cliente { get; private set; } = ClienteVenta.Consumidor;
    public TipoComprobanteFiscal TipoComprobante { get; private set; } = TipoComprobanteFiscal.Consumo;
    public bool EstaVacia => _lineas.Count == 0;

    public TotalesVenta Totales
    {
        get
        {
            var desglose = _lineas.Select(l => Itbis.Desglosar(l.Total, l.Producto.TasaItbis)).ToList();
            return new TotalesVenta(
                desglose.Sum(d => d.BaseImponible),
                _lineas.Sum(l => l.Descuento),
                desglose.Sum(d => d.Impuesto),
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

        var existente = _lineas.FindIndex(l => l.Producto.Id == producto.Id && l.Unidad.UnidadId == unidadId);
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

            Cliente = new ClienteVenta(string.IsNullOrWhiteSpace(nombre) ? ClienteVenta.ConsumidorFinal : nombre.Trim(), normalizado);
            TipoComprobante = tipo;
            Cambio?.Invoke();
            return ResultadoOperacion.Ok();
        }
        catch (DominioException ex)
        {
            return ResultadoOperacion.Falla(ex.Message);
        }
    }

    public void Limpiar()
    {
        _lineas.Clear();
        Cliente = ClienteVenta.Consumidor;
        TipoComprobante = TipoComprobanteFiscal.Consumo;
        Cambio?.Invoke();
    }

    private async Task<Resultado<ResultadoPrecio>> CalcularAsync(Guid productoId, decimal cantidad, Guid unidadId, CancellationToken cancellationToken)
    {
        try
        {
            // La lista de precios del cliente llega con el módulo de clientes (fase 10).
            return Resultado<ResultadoPrecio>.Ok(await catalogo.CalcularPrecioAsync(productoId, cantidad, unidadId, null, cancellationToken));
        }
        catch (DominioException ex)
        {
            return Resultado<ResultadoPrecio>.Falla(ex.Message);
        }
    }
}
