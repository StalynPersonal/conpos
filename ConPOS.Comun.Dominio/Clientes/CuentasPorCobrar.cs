using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Clientes;

public enum EstadoCuentaPorCobrar
{
    Pendiente = 1,
    Saldada = 2,
}

/// <summary>
/// Factura a crédito pendiente de cobro (flujo 3.18). La crea el servidor al recibir la venta y la
/// replica a las cajas, que la muestran al registrar abonos. El saldo baja con abonos y devoluciones.
/// </summary>
public sealed class CuentaPorCobrar : EntidadSincronizable
{
    private CuentaPorCobrar() { }

    private CuentaPorCobrar(Guid id) : base(id) { }

    /// <summary>El Id es el de la venta: una venta a crédito genera una sola cuenta.</summary>
    /// <summary>Cuenta por cobrar de una nota de débito (E33): vence con el plazo de crédito del cliente.</summary>
    public static CuentaPorCobrar DeNotaDebito(NotaDebito nota, int diasCredito) =>
        new(nota.Id)
        {
            ClienteId = nota.ClienteId,
            TerminalId = nota.TerminalId,
            NumeroVenta = nota.NumeroTexto,
            ENcf = nota.ENcf,
            Fecha = nota.Fecha,
            Vencimiento = HoraDominicana.Fecha(nota.Fecha).AddDays(Math.Max(0, diasCredito)),
            Monto = nota.Total,
            Saldo = nota.Total,
            Estado = EstadoCuentaPorCobrar.Pendiente,
            PorcentajePuntos = 0,   // cargos (flete, intereses): no dan puntos
        };

    public static CuentaPorCobrar DeVenta(Venta venta)
    {
        if (venta.ClienteId is not { } clienteId || venta.MontoCredito <= 0)
        {
            throw new DominioException("La venta no es a crédito.");
        }

        return new CuentaPorCobrar(venta.Id)
        {
            ClienteId = clienteId,
            TerminalId = venta.TerminalId,
            NumeroVenta = venta.NumeroTexto,
            ENcf = venta.ENcf,
            Fecha = venta.Fecha,
            Vencimiento = venta.FechaLimitePago ?? HoraDominicana.Fecha(venta.Fecha),
            Monto = venta.MontoCredito,
            Saldo = venta.MontoCredito,
            Estado = EstadoCuentaPorCobrar.Pendiente,
            PorcentajePuntos = venta.PorcentajePuntos,
        };
    }

    public Guid ClienteId { get; private set; }
    public Guid TerminalId { get; private set; }
    public string NumeroVenta { get; private set; } = string.Empty;
    public string? ENcf { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public DateOnly Vencimiento { get; private set; }
    public decimal Monto { get; private set; }
    public decimal Saldo { get; private set; }
    public EstadoCuentaPorCobrar Estado { get; private set; }

    /// <summary>Parte de lo que se cobre de esta cuenta que da puntos de fidelidad (0 a 1; la de la venta).</summary>
    public decimal PorcentajePuntos { get; private set; } = 1m;

    /// <summary>Aplica hasta <paramref name="monto"/> al saldo y devuelve lo aplicado.</summary>
    public decimal Aplicar(decimal monto)
    {
        if (monto <= 0 || Estado == EstadoCuentaPorCobrar.Saldada)
        {
            return 0;
        }

        var aplicado = Math.Min(monto, Saldo);
        Saldo -= aplicado;
        if (Saldo == 0)
        {
            Estado = EstadoCuentaPorCobrar.Saldada;
        }

        return aplicado;
    }

    /// <summary>Días de atraso a la fecha indicada (0 si no ha vencido).</summary>
    public int DiasVencida(DateOnly hoy) => Math.Max(0, hoy.DayNumber - Vencimiento.DayNumber);

    public static CuentaPorCobrar Replicar(
        Guid id, Guid clienteId, string numeroVenta, string? encf, DateTimeOffset fecha, DateOnly vencimiento, decimal monto, decimal saldo,
        EstadoCuentaPorCobrar estado, long version, bool eliminado, decimal porcentajePuntos = 1m)
    {
        var cuenta = new CuentaPorCobrar(id)
        {
            ClienteId = clienteId, NumeroVenta = numeroVenta, ENcf = encf, Fecha = fecha, Vencimiento = vencimiento,
            Monto = monto, Saldo = saldo, Estado = estado, PorcentajePuntos = Math.Clamp(porcentajePuntos, 0, 1),
        };
        cuenta.EstablecerVersionReplicada(version, eliminado);
        return cuenta;
    }
}

/// <summary>A qué factura se aplica parte de un abono.</summary>
public sealed record DatosAplicacion(Guid CuentaId, decimal Monto);

/// <summary>
/// Abono de un cliente a sus facturas a crédito, cobrado en una caja (flujo 3.18). Genera un recibo de
/// ingreso (no es un e-CF). La caja propone a qué facturas aplicarlo; el servidor aplica con los saldos
/// reales: lo que exceda se aplica a otras facturas del cliente y lo que sobre queda como saldo a favor.
/// </summary>
public sealed class Abono : BaseEntity, INoAuditable
{
    private readonly List<AplicacionAbono> _aplicaciones = [];

    private Abono() { }

    private Abono(Guid id) : base(id) { }

    public Guid TerminalId { get; private set; }
    public int NumeroCaja { get; private set; }
    public Guid TurnoId { get; private set; }
    public long Numero { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public Guid ClienteId { get; private set; }
    public string ClienteNombre { get; private set; } = string.Empty;
    public decimal Monto { get; private set; }
    public MetodoPago Metodo { get; private set; }

    /// <summary>Forma del catálogo; null en abonos anteriores al catálogo (= forma base del tipo).</summary>
    public Guid? FormaPagoId { get; private set; }

    public string? FormaPagoNombre { get; private set; }

    public string? Referencia { get; private set; }
    public string Usuario { get; private set; } = string.Empty;

    /// <summary>Parte del abono que no se aplicó a facturas (queda como saldo a favor del cliente).</summary>
    public decimal SinAplicar { get; private set; }

    /// <summary>Puntos de fidelidad ganados con el abono (lo pagado de facturas a crédito, según la parte que acumula).</summary>
    public int PuntosGanados { get; private set; }

    public void AsignarPuntos(int puntos) =>
        PuntosGanados = puntos >= 0 ? puntos : throw new DominioException("Los puntos del abono no pueden ser negativos.");

    public IReadOnlyCollection<AplicacionAbono> Aplicaciones => _aplicaciones;

    /// <summary>Prefijo "{códigoSucursal}{nºcaja}" del número (ej. 0101); vacío en recibos anteriores.</summary>
    public string? CodigoCaja { get; private set; }

    public string NumeroTexto => CodigoCaja is { Length: > 0 } prefijo ? $"RI-{prefijo}-{Numero:D6}" : $"RI-C{NumeroCaja}-{Numero:D6}";

    public static Abono Registrar(
        Guid id, Guid terminalId, int numeroCaja, Guid turnoId, long numero, DateTimeOffset fecha, Guid clienteId, string clienteNombre,
        decimal monto, MetodoPago metodo, string? referencia, string usuario, IReadOnlyCollection<DatosAplicacion> aplicaciones, string? codigoCaja = null,
        Guid? formaPagoId = null, string? formaPagoNombre = null)
    {
        if (monto <= 0)
        {
            throw new DominioException("El abono debe ser mayor que cero.");
        }

        if (metodo is MetodoPago.Credito or MetodoPago.NotaCredito or MetodoPago.Puntos || !Enum.IsDefined(metodo))
        {
            throw new DominioException("Forma de pago no válida para un abono.");
        }

        if (aplicaciones.Any(a => a.Monto <= 0) || aplicaciones.Sum(a => a.Monto) > monto)
        {
            throw new DominioException("Lo aplicado a las facturas no puede superar el abono.");
        }

        var abono = new Abono(id)
        {
            TerminalId = Guardia.Id(terminalId, "La caja"),
            NumeroCaja = numeroCaja,
            CodigoCaja = Guardia.TextoOpcional(codigoCaja, "El código de caja", 4),
            TurnoId = Guardia.Id(turnoId, "El turno"),
            Numero = numero,
            Fecha = fecha,
            ClienteId = Guardia.Id(clienteId, "El cliente"),
            ClienteNombre = Guardia.Texto(clienteNombre, "El cliente", 150),
            Monto = monto,
            Metodo = metodo,
            FormaPagoId = FormaPago.FormaDe(formaPagoId, metodo),
            FormaPagoNombre = Guardia.TextoOpcional(FormaPago.NombreDe(formaPagoNombre, metodo), "La forma de pago", FormaPago.LargoNombre),
            Referencia = Guardia.TextoOpcional(referencia, "La referencia", 60),
            Usuario = Guardia.Texto(usuario, "El usuario", 50),
        };

        foreach (var a in aplicaciones.GroupBy(a => a.CuentaId))
        {
            abono._aplicaciones.Add(new AplicacionAbono(abono.Id, a.Key, a.Sum(x => x.Monto)));
        }

        abono.SinAplicar = monto - abono._aplicaciones.Sum(a => a.Monto);
        return abono;
    }

    /// <summary>Lo que el servidor aplicó de verdad (reemplaza la propuesta de la caja).</summary>
    public void RegistrarAplicacionReal(IReadOnlyCollection<DatosAplicacion> aplicaciones)
    {
        _aplicaciones.Clear();
        foreach (var a in aplicaciones.Where(a => a.Monto > 0))
        {
            _aplicaciones.Add(new AplicacionAbono(Id, a.CuentaId, a.Monto));
        }

        SinAplicar = Monto - _aplicaciones.Sum(a => a.Monto);
    }
}

public sealed class AplicacionAbono : BaseEntity, INoAuditable
{
    private AplicacionAbono() { }

    internal AplicacionAbono(Guid abonoId, Guid cuentaId, decimal monto)
    {
        AbonoId = abonoId;
        CuentaId = cuentaId;
        Monto = monto;
    }

    public Guid AbonoId { get; private set; }
    public Guid CuentaId { get; private set; }
    public decimal Monto { get; private set; }
}

/// <summary>Antigüedad de saldos (0-30, 31-60, 61-90, +90 días de atraso).</summary>
public sealed record AntiguedadSaldos(decimal PorVencer, decimal De1a30, decimal De31a60, decimal De61a90, decimal MasDe90)
{
    public decimal Total => PorVencer + De1a30 + De31a60 + De61a90 + MasDe90;

    public static AntiguedadSaldos Calcular(IEnumerable<CuentaPorCobrar> cuentas, DateOnly hoy)
    {
        decimal porVencer = 0, a30 = 0, a60 = 0, a90 = 0, mas = 0;
        foreach (var c in cuentas.Where(c => c.Estado == EstadoCuentaPorCobrar.Pendiente))
        {
            switch (c.DiasVencida(hoy))
            {
                case 0: porVencer += c.Saldo; break;
                case <= 30: a30 += c.Saldo; break;
                case <= 60: a60 += c.Saldo; break;
                case <= 90: a90 += c.Saldo; break;
                default: mas += c.Saldo; break;
            }
        }

        return new AntiguedadSaldos(porVencer, a30, a60, a90, mas);
    }
}
