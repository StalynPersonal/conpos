using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Inventario;

public enum TipoMovimiento
{
    InventarioInicial = 1,
    Compra = 2,
    DevolucionCompra = 3,
    Venta = 4,
    DevolucionVenta = 5,
    AjusteEntrada = 6,
    AjusteSalida = 7,
    TransferenciaSalida = 8,
    TransferenciaEntrada = 9,
}

public static class TiposMovimiento
{
    public static bool EsEntrada(TipoMovimiento tipo) => tipo is
        TipoMovimiento.InventarioInicial or TipoMovimiento.Compra or TipoMovimiento.DevolucionVenta
        or TipoMovimiento.AjusteEntrada or TipoMovimiento.TransferenciaEntrada;

    public static string Nombre(TipoMovimiento tipo) => tipo switch
    {
        TipoMovimiento.InventarioInicial => "Inventario inicial",
        TipoMovimiento.Compra => "Compra",
        TipoMovimiento.DevolucionCompra => "Devolución a suplidor",
        TipoMovimiento.Venta => "Venta",
        TipoMovimiento.DevolucionVenta => "Devolución de cliente",
        TipoMovimiento.AjusteEntrada => "Ajuste (+)",
        TipoMovimiento.AjusteSalida => "Ajuste (−)",
        TipoMovimiento.TransferenciaSalida => "Transferencia enviada",
        TipoMovimiento.TransferenciaEntrada => "Transferencia recibida",
        _ => tipo.ToString(),
    };
}

/// <summary>
/// Movimiento de inventario: inmutable, nunca se modifica ni se borra (se corrige con otro movimiento).
/// El Id lo genera el origen (caja o servidor) para que reenviarlo no lo duplique.
/// </summary>
public sealed class MovimientoInventario : BaseEntity, INoAuditable
{
    private MovimientoInventario() { }

    public MovimientoInventario(
        Guid id, Guid productoId, Guid almacenId, TipoMovimiento tipo, decimal cantidad, decimal? costoUnitario,
        string referencia, string? motivo, DateTimeOffset fecha, string? usuario, Guid? terminalId, Guid? origenLineaId = null)
        : base(id)
    {
        if (cantidad <= 0)
        {
            throw new DominioException("La cantidad del movimiento debe ser mayor que cero.");
        }

        if (costoUnitario is < 0)
        {
            throw new DominioException("El costo no puede ser negativo.");
        }

        ProductoId = Guardia.Id(productoId, "El producto");
        AlmacenId = Guardia.Id(almacenId, "El almacén");
        Tipo = Enum.IsDefined(tipo) ? tipo : throw new DominioException("Tipo de movimiento no reconocido.");
        Cantidad = cantidad;
        CostoUnitario = costoUnitario ?? 0;
        TraeCosto = costoUnitario is not null;
        Referencia = Guardia.Texto(referencia, "La referencia", 100);
        Motivo = Guardia.TextoOpcional(motivo, "El motivo", 300);
        Fecha = fecha;
        Usuario = usuario;
        TerminalId = terminalId;
        OrigenLineaId = origenLineaId;
    }

    /// <summary>
    /// Línea de venta o devolución de un kit que originó este movimiento de componente (fase 16). Con él se suma el
    /// costo de la línea del kit. En los productos simples es null: el Id del movimiento ya es el de la línea.
    /// </summary>
    public Guid? OrigenLineaId { get; private set; }

    public Guid ProductoId { get; private set; }
    public Guid AlmacenId { get; private set; }
    public TipoMovimiento Tipo { get; private set; }

    /// <summary>Siempre positiva, en unidad base. El signo lo da el tipo.</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>Costo por unidad base: el de la compra en entradas con costo; el promedio vigente en salidas.</summary>
    public decimal CostoUnitario { get; private set; }

    /// <summary>La entrada trae su propio costo (compra, inventario inicial...) y por tanto mueve el costo promedio.</summary>
    public bool TraeCosto { get; private set; }

    public string Referencia { get; private set; } = string.Empty;
    public string? Motivo { get; private set; }

    /// <summary>Cuándo ocurrió (en la caja puede ser horas antes de llegar al servidor).</summary>
    public DateTimeOffset Fecha { get; private set; }

    public string? Usuario { get; private set; }
    public Guid? TerminalId { get; private set; }

    /// <summary>Existencia del almacén después de aplicar este movimiento (para el kárdex).</summary>
    public decimal SaldoDespues { get; private set; }

    public decimal CostoPromedioDespues { get; private set; }

    public bool EsEntrada => TiposMovimiento.EsEntrada(Tipo);

    public decimal CantidadConSigno => EsEntrada ? Cantidad : -Cantidad;

    internal void RegistrarResultado(decimal costoUnitario, decimal saldo, decimal costoPromedio)
    {
        CostoUnitario = costoUnitario;
        SaldoDespues = saldo;
        CostoPromedioDespues = costoPromedio;
    }
}
