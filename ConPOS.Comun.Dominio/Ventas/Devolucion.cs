using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Dominio.Ventas;

public enum FormaReembolso
{
    /// <summary>Se devuelve el dinero en efectivo (sale de la caja).</summary>
    Efectivo = 1,

    /// <summary>Se rebaja de la cuenta por cobrar de la venta a crédito.</summary>
    RebajaCredito = 2,

    /// <summary>Reverso por el mismo medio (tarjeta o transferencia): no afecta el efectivo de la caja.</summary>
    MismoMedio = 3,

    /// <summary>
    /// No se entrega dinero: la nota de crédito queda como crédito a favor del cliente y se usa como forma de pago
    /// en otra factura. Es la forma de todas las devoluciones nuevas; las anteriores conservan la suya.
    /// </summary>
    CreditoAFavor = 4,
}

public static class FormasReembolso
{
    public static string Nombre(FormaReembolso forma) => forma switch
    {
        FormaReembolso.Efectivo => "Efectivo",
        FormaReembolso.RebajaCredito => "Rebaja de crédito",
        FormaReembolso.MismoMedio => "Mismo medio de pago",
        FormaReembolso.CreditoAFavor => "Crédito a favor",
        _ => forma.ToString(),
    };
}

/// <summary>Lo que ya se devolvió de una línea de la venta en devoluciones anteriores.</summary>
public sealed record DevueltoLinea(decimal Cantidad, decimal Total);

public sealed record DatosLineaDevolucion(Guid LineaVentaId, decimal Cantidad);

/// <summary>
/// Devolución de mercancía (flujo 3.11). Se emite una nota de crédito E34 que referencia el e-NCF de la
/// venta y la mercancía vuelve al inventario. No se entrega dinero: la nota queda como crédito a favor del cliente
/// y se usa como forma de pago en otra factura. No se puede devolver más de
/// lo vendido menos lo ya devuelto. Requiere autorización de un supervisor y un motivo.
/// </summary>
public sealed class Devolucion : BaseEntity, INoAuditable
{
    private readonly List<LineaDevolucion> _lineas = [];

    private Devolucion() { }

    private Devolucion(Guid id) : base(id) { }

    public Guid TerminalId { get; private set; }
    public int NumeroCaja { get; private set; }
    public Guid TurnoId { get; private set; }
    public long Numero { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public string AutorizadoPor { get; private set; } = string.Empty;
    public string Motivo { get; private set; } = string.Empty;

    public Guid VentaId { get; private set; }
    public string NumeroVenta { get; private set; } = string.Empty;
    public string ENcfOriginal { get; private set; } = string.Empty;
    public DateTimeOffset FechaVenta { get; private set; }
    public Guid? ClienteId { get; private set; }
    public string ClienteNombre { get; private set; } = string.Empty;
    public string? ClienteDocumento { get; private set; }

    public FormaReembolso FormaReembolso { get; private set; }

    /// <summary>e-NCF de la nota de crédito (E34).</summary>
    public string? ENcf { get; private set; }

    /// <summary>1: anula la venta completa (se devolvió todo). 3: corrige montos (devolución parcial).</summary>
    public int CodigoModificacion { get; private set; }

    public decimal Subtotal { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total { get; private set; }

    /// <summary>Puntos de fidelidad que se le quitan al cliente: la parte devuelta de los que ganó con la venta.</summary>
    public int PuntosDescontados { get; private set; }

    /// <summary>Los calcula la caja (ver <c>ProgramaPuntos.PuntosADescontar</c>) y viajan con la devolución.</summary>
    public void AsignarPuntos(int puntos)
    {
        if (puntos < 0 || (puntos > 0 && ClienteId is null))
        {
            throw new DominioException("Los puntos descontados de la devolución no son válidos.");
        }

        PuntosDescontados = puntos;
    }

    public IReadOnlyCollection<LineaDevolucion> Lineas => _lineas;

    /// <summary>Prefijo "{códigoSucursal}{nºcaja}" del número (ej. 0101); vacío en devoluciones anteriores.</summary>
    public string? CodigoCaja { get; private set; }

    public string NumeroTexto => CodigoCaja is { Length: > 0 } prefijo ? $"DEV-{prefijo}-{Numero:D6}" : $"DEV-C{NumeroCaja}-{Numero:D6}";

    public IReadOnlyList<DesgloseTasa> DesgloseItbis => Catalogo.Itbis.DesglosarDocumento(_lineas.Select(l => (l.Total, l.TasaItbis)));

    /// <summary>La DGII exige indicar si la nota de crédito se emite más de 30 días después de la venta.</summary>
    public bool MasDe30Dias => HoraDominicana.Fecha(Fecha).DayNumber - HoraDominicana.Fecha(FechaVenta).DayNumber > 30;

    public static Devolucion Registrar(
        Guid id, Guid terminalId, int numeroCaja, Guid turnoId, long numero, DateTimeOffset fecha, string usuario, string autorizadoPor,
        string motivo, Venta venta, IReadOnlyDictionary<Guid, DevueltoLinea> yaDevuelto, IReadOnlyCollection<DatosLineaDevolucion> lineas,
        FormaReembolso forma, string? codigoCaja = null)
    {
        if (venta.ENcf is null)
        {
            throw new DominioException("La venta no tiene e-NCF: no se puede emitir la nota de crédito.");
        }

        if (lineas.Count == 0 || lineas.All(l => l.Cantidad <= 0))
        {
            throw new DominioException("Indique qué artículos se devuelven.");
        }

        if (!Enum.IsDefined(forma))
        {
            throw new DominioException("Forma de reembolso no reconocida.");
        }

        if (forma == FormaReembolso.RebajaCredito && !venta.EsCredito)
        {
            throw new DominioException("Solo se rebaja del crédito si la venta fue a crédito.");
        }

        var devolucion = new Devolucion(id)
        {
            TerminalId = Guardia.Id(terminalId, "La caja"),
            NumeroCaja = numeroCaja,
            CodigoCaja = Guardia.TextoOpcional(codigoCaja, "El código de caja", 4),
            TurnoId = Guardia.Id(turnoId, "El turno"),
            Numero = numero >= 1 ? numero : throw new DominioException("El número de la devolución debe ser mayor que cero."),
            Fecha = fecha,
            Usuario = Guardia.Texto(usuario, "El usuario", 50),
            AutorizadoPor = Guardia.Texto(autorizadoPor, "La autorización del supervisor", 50),
            Motivo = Guardia.Texto(motivo, "El motivo de la devolución", 200),
            VentaId = venta.Id,
            NumeroVenta = venta.NumeroTexto,
            ENcfOriginal = venta.ENcf,
            FechaVenta = venta.Fecha,
            ClienteId = venta.ClienteId,
            ClienteNombre = venta.ClienteNombre,
            ClienteDocumento = venta.ClienteDocumento,
            FormaReembolso = forma,
        };

        var orden = 1;
        foreach (var datos in lineas.Where(l => l.Cantidad > 0).GroupBy(l => l.LineaVentaId))
        {
            var original = venta.Lineas.FirstOrDefault(l => l.Id == datos.Key)
                ?? throw new DominioException("Un artículo no pertenece a la venta.");
            var previo = yaDevuelto.GetValueOrDefault(original.Id) ?? new DevueltoLinea(0, 0);
            devolucion._lineas.Add(new LineaDevolucion(devolucion.Id, orden++, original, datos.Sum(d => d.Cantidad), previo));
        }

        // Código 1 (anula el e-NCF modificado) solo si ESTA nota devuelve toda la venta de una vez. Si antes hubo
        // devoluciones, esta nota no vale la factura completa: corrige montos (código 3), aunque con ella vuelva todo.
        var todo = yaDevuelto.Values.All(d => d.Cantidad == 0) && venta.Lineas.All(l =>
            devolucion._lineas.Where(d => d.LineaVentaId == l.Id).Sum(d => d.Cantidad) >= l.Cantidad);
        devolucion.CodigoModificacion = todo ? 1 : 3;

        var desglose = devolucion.DesgloseItbis;
        devolucion.Subtotal = desglose.Sum(d => d.BaseImponible);
        devolucion.Itbis = desglose.Sum(d => d.Itbis);
        devolucion.Total = devolucion._lineas.Sum(l => l.Total);
        return devolucion;
    }

    public void AsignarENcf(string encf)
    {
        if (ENcf is not null)
        {
            throw new DominioException("La devolución ya tiene e-NCF.");
        }

        if (!NumeroENcf.TryLeer(encf, out var tipo, out _) || tipo != TipoComprobanteFiscal.NotaCredito)
        {
            throw new DominioException($"El e-NCF {encf} no es de nota de crédito (E34).");
        }

        ENcf = encf;
    }
}

public sealed class LineaDevolucion : BaseEntity, INoAuditable
{
    private LineaDevolucion() { }

    internal LineaDevolucion(Guid devolucionId, int orden, LineaVenta original, decimal cantidad, DevueltoLinea previo)
    {
        var disponible = original.Cantidad - previo.Cantidad;
        if (cantidad > disponible)
        {
            throw new DominioException(
                $"De \"{original.Descripcion}\" se pueden devolver como máximo {disponible:0.####} (vendido {original.Cantidad:0.####}, ya devuelto {previo.Cantidad:0.####}).");
        }

        DevolucionId = devolucionId;
        Orden = orden;
        LineaVentaId = original.Id;
        ProductoId = original.ProductoId;
        Codigo = original.Codigo;
        Descripcion = original.Descripcion;
        UnidadId = original.UnidadId;
        Unidad = original.Unidad;
        Cantidad = cantidad;
        CantidadBase = decimal.Round(original.CantidadBase * cantidad / original.Cantidad, 4, MidpointRounding.AwayFromZero);
        PrecioUnitario = original.PrecioUnitario;
        TasaItbis = original.TasaItbis;
        EsServicio = original.EsServicio;

        // Lo último que queda de la línea se devuelve por el saldo exacto (sin diferencias de centavos).
        Total = cantidad == disponible
            ? original.Total - previo.Total
            : Montos.Redondear(original.Total * cantidad / original.Cantidad);
        // Igual que en la venta: importe = precio × cantidad; el descuento es la diferencia con el total.
        Importe = Math.Max(Total, Montos.Redondear(original.PrecioUnitario * cantidad));
        Descuento = Importe - Total;
    }

    public Guid DevolucionId { get; private set; }
    public int Orden { get; private set; }
    public Guid LineaVentaId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Codigo { get; private set; } = string.Empty;
    public string Descripcion { get; private set; } = string.Empty;
    public Guid UnidadId { get; private set; }
    public string Unidad { get; private set; } = string.Empty;
    public decimal Cantidad { get; private set; }

    /// <summary>Cantidad en unidad base: la que vuelve al inventario.</summary>
    public decimal CantidadBase { get; private set; }

    public decimal PrecioUnitario { get; private set; }
    public decimal Importe { get; private set; }
    public decimal Descuento { get; private set; }
    public decimal Total { get; private set; }
    public TasaItbis TasaItbis { get; private set; }

    /// <summary>Copiado de la línea de venta: un servicio no reingresa al inventario.</summary>
    public bool EsServicio { get; private set; }
}
