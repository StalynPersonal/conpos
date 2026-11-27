using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Compras;

public enum TipoNotaSuplidor
{
    /// <summary>El suplidor rebaja lo que se le debe (devolución de mercancía, descuento, error de precio).</summary>
    NotaCredito = 1,

    /// <summary>El suplidor cobra más por una factura (flete, intereses, diferencia de precio).</summary>
    NotaDebito = 2,
}

/// <summary>Producto devuelto al suplidor con una nota de crédito: sale del inventario al costo promedio.</summary>
public sealed record DatosLineaDevolucionCompra(Guid ProductoId, decimal Cantidad, decimal CostoUnitario);

/// <summary>
/// Nota de crédito o de débito que emite un suplidor sobre una de sus facturas, con su NCF (B04/E34 o B03/E33). La de
/// crédito puede traer la devolución de la mercancía y rebaja las cuentas por pagar; la de débito crea una cuenta por
/// pagar nueva. Las dos van al 606 con el NCF de la factura que modifican.
/// </summary>
public sealed class NotaSuplidor : EntidadAuditable
{
    private readonly List<LineaDevolucionCompra> _lineas = [];
    private readonly List<AplicacionNotaSuplidor> _aplicaciones = [];

    private NotaSuplidor() { }

    public long Numero { get; private set; }
    public TipoNotaSuplidor Tipo { get; private set; }
    public Guid SuplidorId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public DateOnly FechaComprobante { get; private set; }

    /// <summary>NCF de la nota, emitido por el suplidor.</summary>
    public string Ncf { get; private set; } = string.Empty;

    /// <summary>NCF de la factura del suplidor que modifica.</summary>
    public string NcfModificado { get; private set; } = string.Empty;

    public int TipoBienServicio { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total => Subtotal + Itbis;
    public string Motivo { get; private set; } = string.Empty;
    public string Usuario { get; private set; } = string.Empty;

    /// <summary>Almacén del que sale la mercancía devuelta (solo si hay líneas).</summary>
    public Guid? AlmacenId { get; private set; }

    public IReadOnlyCollection<LineaDevolucionCompra> Lineas => _lineas;
    public IReadOnlyCollection<AplicacionNotaSuplidor> Aplicaciones => _aplicaciones;

    public string NumeroTexto => $"{(Tipo == TipoNotaSuplidor.NotaCredito ? "NCS" : "NDS")}-{Numero:D6}";

    /// <param name="subtotal">Sin ITBIS. Con líneas de devolución, si viene en 0 se toma la suma de las líneas.</param>
    public static NotaSuplidor Registrar(
        long numero, TipoNotaSuplidor tipo, Guid suplidorId, DateTimeOffset fecha, DateOnly fechaComprobante, string ncf, string ncfModificado,
        int tipoBienServicio, decimal subtotal, decimal itbis, string motivo, string usuario, Guid? almacenId,
        IReadOnlyCollection<DatosLineaDevolucionCompra> lineas)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new DominioException("Tipo de nota no reconocido.");
        }

        if (tipo == TipoNotaSuplidor.NotaDebito && lineas.Count > 0)
        {
            throw new DominioException("Una nota de débito no devuelve mercancía.");
        }

        if (lineas.Count > 0 && (almacenId is null || almacenId == Guid.Empty))
        {
            throw new DominioException("Indique el almacén del que sale la mercancía devuelta.");
        }

        if (lineas.Any(l => l.Cantidad <= 0 || l.CostoUnitario < 0))
        {
            throw new DominioException("Las cantidades devueltas deben ser mayores que cero.");
        }

        if (lineas.GroupBy(l => l.ProductoId).Any(g => g.Count() > 1))
        {
            throw new DominioException("Un producto aparece dos veces en la devolución.");
        }

        if (subtotal == 0 && lineas.Count > 0)
        {
            subtotal = lineas.Sum(l => Montos.Redondear(l.Cantidad * l.CostoUnitario));
        }

        if (subtotal <= 0 || itbis < 0)
        {
            throw new DominioException("El monto de la nota debe ser mayor que cero.");
        }

        var nota = new NotaSuplidor
        {
            Numero = numero,
            Tipo = tipo,
            SuplidorId = Guardia.Id(suplidorId, "El suplidor"),
            Fecha = fecha,
            FechaComprobante = fechaComprobante,
            Ncf = FormatoNcf.Normalizar(ncf) ?? throw new DominioException("Indique el NCF de la nota del suplidor."),
            NcfModificado = FormatoNcf.Normalizar(ncfModificado) ?? throw new DominioException("Indique el NCF de la factura que modifica."),
            TipoBienServicio = TiposBienServicio.Validar(tipoBienServicio),
            Subtotal = Montos.Redondear(subtotal),
            Itbis = Montos.Redondear(itbis),
            Motivo = Guardia.Texto(motivo, "El motivo", 200),
            Usuario = Guardia.Texto(usuario, "El usuario", 100),
            AlmacenId = lineas.Count > 0 ? almacenId : null,
        };

        foreach (var linea in lineas)
        {
            nota._lineas.Add(new LineaDevolucionCompra(nota.Id, linea.ProductoId, linea.Cantidad, linea.CostoUnitario));
        }

        return nota;
    }

    /// <summary>
    /// Nota de crédito: rebaja primero la factura que modifica y luego las demás, de la más antigua a la más nueva. No puede
    /// quedar sin aplicar (si el suplidor devuelve el dinero, no es una nota contra la deuda).
    /// </summary>
    public void Aplicar(IEnumerable<CuentaPorPagar> cuentas)
    {
        if (Tipo != TipoNotaSuplidor.NotaCredito)
        {
            throw new InvalidOperationException("Solo la nota de crédito se aplica a las cuentas por pagar.");
        }

        var restante = Total;
        foreach (var cuenta in cuentas.OrderBy(c => c.Documento == NcfModificado ? 0 : 1).ThenBy(c => c.Fecha))
        {
            if (restante <= 0)
            {
                break;
            }

            var aplicado = cuenta.Aplicar(restante);
            if (aplicado > 0)
            {
                _aplicaciones.Add(new AplicacionNotaSuplidor(Id, cuenta.Id, aplicado));
                restante -= aplicado;
            }
        }

        if (restante > 0)
        {
            throw new DominioException($"La nota de crédito supera lo que se le debe al suplidor en RD$ {restante:N2}.");
        }
    }
}

public sealed class LineaDevolucionCompra : BaseEntity, INoAuditable
{
    private LineaDevolucionCompra() { }

    internal LineaDevolucionCompra(Guid notaId, Guid productoId, decimal cantidad, decimal costoUnitario)
    {
        NotaId = notaId;
        ProductoId = Guardia.Id(productoId, "El producto");
        Cantidad = cantidad;
        CostoUnitario = costoUnitario;
    }

    public Guid NotaId { get; private set; }
    public Guid ProductoId { get; private set; }
    public decimal Cantidad { get; private set; }

    /// <summary>Lo que el suplidor acredita por unidad (sin ITBIS). El inventario sale al costo promedio.</summary>
    public decimal CostoUnitario { get; private set; }
}

public sealed class AplicacionNotaSuplidor : BaseEntity, INoAuditable
{
    private AplicacionNotaSuplidor() { }

    internal AplicacionNotaSuplidor(Guid notaId, Guid cuentaId, decimal monto)
    {
        NotaId = notaId;
        CuentaId = cuentaId;
        Monto = monto;
    }

    public Guid NotaId { get; private set; }
    public Guid CuentaId { get; private set; }
    public decimal Monto { get; private set; }
}
