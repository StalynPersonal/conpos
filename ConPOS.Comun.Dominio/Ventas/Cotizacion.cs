using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Dominio.Ventas;

public enum EstadoCotizacion
{
    Vigente = 1,
    Facturada = 2,
    Anulada = 3,
}

/// <summary>
/// Cotización (flujo 3.6): no mueve inventario ni usa e-NCF. Guarda los precios cotizados; al cargarla
/// en el POS se puede respetar el precio cotizado (si no venció) o tomar el actual.
/// </summary>
public sealed class Cotizacion : BaseEntity, INoAuditable
{
    public const int VigenciaMaximaDias = 180;

    private readonly List<LineaCotizacion> _lineas = [];

    private Cotizacion() { }

    private Cotizacion(Guid id) : base(id) { }

    public Guid TerminalId { get; private set; }
    public int NumeroCaja { get; private set; }
    public long Numero { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public DateOnly VenceEn { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public Guid? ClienteId { get; private set; }
    public string ClienteNombre { get; private set; } = string.Empty;
    public string? ClienteDocumento { get; private set; }
    public TipoComprobanteFiscal TipoComprobante { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal Descuento { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total { get; private set; }
    public EstadoCotizacion Estado { get; private set; }
    public Guid? VentaId { get; private set; }
    public DateTimeOffset? AnuladaEn { get; private set; }
    public string? AnuladaPor { get; private set; }
    public string? MotivoAnulacion { get; private set; }

    public IReadOnlyCollection<LineaCotizacion> Lineas => _lineas;

    /// <summary>Prefijo "{códigoSucursal}{nºcaja}" del número (ej. 0101); vacío en cotizaciones anteriores.</summary>
    public string? CodigoCaja { get; private set; }

    public string NumeroTexto => CodigoCaja is { Length: > 0 } prefijo ? $"COT-{prefijo}-{Numero:D6}" : FormatearNumero(NumeroCaja, Numero);

    public IReadOnlyList<DesgloseTasa> DesgloseItbis => Catalogo.Itbis.DesglosarDocumento(_lineas.Select(l => (l.Total, l.TasaItbis)));

    public static string FormatearNumero(int numeroCaja, long numero) => $"COT-C{numeroCaja}-{numero:D6}";

    public bool EstaVencida(DateOnly hoy) => hoy > VenceEn;

    public static Cotizacion Registrar(
        Guid id, Guid terminalId, int numeroCaja, long numero, DateTimeOffset fecha, int vigenciaDias, string usuario,
        ClienteVenta cliente, Guid? clienteId, TipoComprobanteFiscal tipo, IReadOnlyCollection<DatosLineaVenta> lineas, string? codigoCaja = null)
    {
        if (lineas.Count == 0)
        {
            throw new DominioException("La cotización no tiene artículos.");
        }

        if (vigenciaDias is < 1 or > VigenciaMaximaDias)
        {
            throw new DominioException($"La vigencia debe estar entre 1 y {VigenciaMaximaDias} días.");
        }

        var cotizacion = new Cotizacion(id)
        {
            TerminalId = Guardia.Id(terminalId, "La caja"),
            NumeroCaja = numeroCaja,
            CodigoCaja = Guardia.TextoOpcional(codigoCaja, "El código de caja", 4),
            Numero = numero >= 1 ? numero : throw new DominioException("El número de la cotización debe ser mayor que cero."),
            Fecha = fecha,
            VenceEn = HoraDominicana.Fecha(fecha).AddDays(vigenciaDias),
            Usuario = Guardia.Texto(usuario, "El usuario", 50),
            ClienteId = clienteId == Guid.Empty ? null : clienteId,
            ClienteNombre = string.IsNullOrWhiteSpace(cliente.Nombre) ? ClienteVenta.ConsumidorFinal : Guardia.Texto(cliente.Nombre, "El cliente", 150),
            ClienteDocumento = Venta.NormalizarDocumento(cliente.Documento),
            TipoComprobante = tipo,
            Estado = EstadoCotizacion.Vigente,
        };

        var orden = 1;
        foreach (var datos in lineas)
        {
            cotizacion._lineas.Add(new LineaCotizacion(cotizacion.Id, orden++, datos));
        }

        var desglose = cotizacion.DesgloseItbis;
        cotizacion.Descuento = cotizacion._lineas.Sum(l => l.Descuento);
        cotizacion.Subtotal = desglose.Sum(d => d.BaseImponible);
        cotizacion.Itbis = desglose.Sum(d => d.Itbis);
        cotizacion.Total = cotizacion._lineas.Sum(l => l.Total);
        return cotizacion;
    }

    /// <summary>Una cotización vigente (o vencida) que el cliente no va a comprar. Una facturada no se anula.</summary>
    public void Anular(string usuario, string motivo, DateTimeOffset fecha)
    {
        if (Estado == EstadoCotizacion.Facturada)
        {
            throw new DominioException($"La cotización {NumeroTexto} ya fue facturada: no se puede anular.");
        }

        if (Estado == EstadoCotizacion.Anulada)
        {
            return;
        }

        AnuladaPor = Guardia.Texto(usuario, "El usuario", 50);
        MotivoAnulacion = Guardia.Texto(motivo, "El motivo de la anulación", 200);
        AnuladaEn = fecha;
        Estado = EstadoCotizacion.Anulada;
    }

    public void MarcarFacturada(Guid ventaId)
    {
        if (Estado == EstadoCotizacion.Anulada)
        {
            throw new DominioException("La cotización está anulada.");
        }

        Estado = EstadoCotizacion.Facturada;
        VentaId = ventaId;
    }
}

public sealed class LineaCotizacion : BaseEntity, INoAuditable
{
    private LineaCotizacion() { }

    internal LineaCotizacion(Guid cotizacionId, int orden, DatosLineaVenta datos) : base(datos.Id)
    {
        if (datos.Cantidad <= 0 || datos.CantidadBase <= 0)
        {
            throw new DominioException("La cantidad debe ser mayor que cero.");
        }

        if (datos.DescuentoPorcentaje is < 0 or > 100)
        {
            throw new DominioException("El descuento debe estar entre 0% y 100%.");
        }

        CotizacionId = cotizacionId;
        Orden = orden;
        ProductoId = Guardia.Id(datos.ProductoId, "El producto");
        Codigo = Guardia.Texto(datos.Codigo, "El código", 30);
        Descripcion = Guardia.Texto(datos.Descripcion, "La descripción", 200);
        UnidadId = Guardia.Id(datos.UnidadId, "La unidad");
        Unidad = Guardia.Texto(datos.Unidad, "La unidad", 10);
        Cantidad = datos.Cantidad;
        CantidadBase = datos.CantidadBase;
        PrecioUnitario = datos.PrecioUnitario;
        Importe = datos.Importe;
        DescuentoPorcentaje = datos.DescuentoPorcentaje;
        DescuentoPromocion = Math.Clamp(datos.DescuentoPromocion + datos.DescuentoFactura, 0, datos.Importe);
        PromocionNombre = DescuentoPromocion > 0 ? Guardia.TextoOpcional(datos.PromocionNombre, "La promoción", 60) : null;
        Descuento = DescuentoPromocion + Montos.Redondear((datos.Importe - DescuentoPromocion) * datos.DescuentoPorcentaje / 100m);
        Total = Importe - Descuento;
        TasaItbis = datos.TasaItbis;
        Etiqueta = Guardia.TextoOpcional(datos.Etiqueta, "La etiqueta", 50);
    }

    /// <summary>Descuento de promociones con el que se cotizó (fase 15). Al facturar con el precio cotizado, se respeta.</summary>
    public decimal DescuentoPromocion { get; private set; }

    public string? PromocionNombre { get; private set; }

    /// <summary>Precio efectivo por unidad vendida con la promoción ya aplicada (lo que se respeta al facturar).</summary>
    public decimal PrecioConPromocion => Cantidad == 0 ? PrecioUnitario : Montos.Redondear((Importe - DescuentoPromocion) / Cantidad);

    public Guid CotizacionId { get; private set; }
    public int Orden { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Codigo { get; private set; } = string.Empty;
    public string Descripcion { get; private set; } = string.Empty;
    public Guid UnidadId { get; private set; }
    public string Unidad { get; private set; } = string.Empty;
    public decimal Cantidad { get; private set; }
    public decimal CantidadBase { get; private set; }
    public decimal PrecioUnitario { get; private set; }
    public decimal Importe { get; private set; }
    public decimal DescuentoPorcentaje { get; private set; }
    public decimal Descuento { get; private set; }
    public decimal Total { get; private set; }
    public TasaItbis TasaItbis { get; private set; }
    public string? Etiqueta { get; private set; }
}
