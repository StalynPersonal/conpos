using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Turnos;

public enum EstadoTurno
{
    Abierto = 1,
    Cerrado = 2,
}

public enum TipoMovimientoCaja
{
    /// <summary>Entrada de efectivo (ej. cambio que trae el supervisor).</summary>
    Entrada = 1,

    /// <summary>Salida de efectivo (ej. un gasto menor pagado desde la caja).</summary>
    Salida = 2,

    /// <summary>Retiro parcial a bóveda.</summary>
    Retiro = 3,

    /// <summary>Pago en efectivo a un suplidor: el servidor lo aplica a sus cuentas por pagar (no es un gasto).</summary>
    PagoSuplidor = 4,
}

public static class TiposMovimientoCaja
{
    public static string Nombre(TipoMovimientoCaja tipo) => tipo switch
    {
        TipoMovimientoCaja.Entrada => "Entrada de efectivo",
        TipoMovimientoCaja.Salida => "Salida de efectivo",
        TipoMovimientoCaja.Retiro => "Retiro a bóveda",
        TipoMovimientoCaja.PagoSuplidor => "Pago a suplidor",
        _ => tipo.ToString(),
    };

    public static bool RestaEfectivo(TipoMovimientoCaja tipo) =>
        tipo is TipoMovimientoCaja.Salida or TipoMovimientoCaja.Retiro or TipoMovimientoCaja.PagoSuplidor;
}

/// <summary>Billetes y monedas del peso dominicano para el conteo del cierre.</summary>
public static class Denominaciones
{
    public static IReadOnlyList<decimal> PesoDominicano { get; } = [2000, 1000, 500, 200, 100, 50, 25, 10, 5, 1];
}

public sealed record ConteoDenominacion(decimal Valor, int Cantidad)
{
    public decimal Total => Valor * Cantidad;
}

/// <summary>
/// Turno de un cajero en una caja: desde la apertura con el fondo inicial hasta el cierre con el cuadre.
/// Una caja tiene a lo sumo un turno abierto.
/// </summary>
public sealed class Turno : BaseEntity, INoAuditable
{
    private readonly List<DenominacionContada> _denominaciones = [];

    private Turno() { }

    private Turno(Guid id) : base(id) { }

    public Turno(Guid terminalId, Guid usuarioId, string usuario, string nombreUsuario, decimal fondoInicial, DateTimeOffset abiertoEn)
    {
        Abrir(terminalId, usuarioId, usuario, nombreUsuario, fondoInicial, abiertoEn);
    }

    /// <summary>Copia en el servidor del turno abierto en una caja (mismo Id).</summary>
    public static Turno Replicar(Guid id, Guid terminalId, Guid usuarioId, string usuario, string nombreUsuario, decimal fondoInicial, DateTimeOffset abiertoEn)
    {
        var turno = new Turno(id);
        turno.Abrir(terminalId, usuarioId, usuario, nombreUsuario, fondoInicial, abiertoEn);
        return turno;
    }

    private void Abrir(Guid terminalId, Guid usuarioId, string usuario, string nombreUsuario, decimal fondoInicial, DateTimeOffset abiertoEn)
    {
        if (fondoInicial < 0)
        {
            throw new DominioException("El fondo inicial no puede ser negativo.");
        }

        TerminalId = Guardia.Id(terminalId, "La caja");
        UsuarioId = Guardia.Id(usuarioId, "El usuario");
        Usuario = Guardia.Texto(usuario, "El usuario", 50);
        NombreUsuario = Guardia.Texto(nombreUsuario, "El nombre del usuario", 150);
        FondoInicial = Catalogo.Montos.Redondear(fondoInicial);
        AbiertoEn = abiertoEn;
        Estado = EstadoTurno.Abierto;
    }

    public Guid TerminalId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public string NombreUsuario { get; private set; } = string.Empty;
    public decimal FondoInicial { get; private set; }
    public DateTimeOffset AbiertoEn { get; private set; }
    public EstadoTurno Estado { get; private set; }

    public DateTimeOffset? CerradoEn { get; private set; }
    public string? CerradoPor { get; private set; }
    public decimal? EfectivoEsperado { get; private set; }
    public decimal? EfectivoContado { get; private set; }

    /// <summary>Contado − esperado: negativo es faltante, positivo es sobrante.</summary>
    public decimal? Diferencia { get; private set; }

    public string? MotivoDiferencia { get; private set; }
    public string? AutorizadoPor { get; private set; }
    public decimal? TotalVendido { get; private set; }

    public IReadOnlyCollection<DenominacionContada> Denominaciones => _denominaciones;

    public bool EstaAbierto => Estado == EstadoTurno.Abierto;

    /// <summary>
    /// El servidor registra el cierre tal como lo hizo la caja: la caja ya validó la tolerancia y la
    /// autorización del supervisor, y el cierre es un hecho consumado que no se puede rechazar.
    /// </summary>
    public void RegistrarCierreRecibido(
        decimal efectivoEsperado, decimal efectivoContado, decimal totalVendido, string? motivo, string? autorizadoPor,
        string cerradoPor, DateTimeOffset cerradoEn, IReadOnlyCollection<ConteoDenominacion> conteo)
    {
        if (!EstaAbierto)
        {
            return;
        }

        EfectivoEsperado = efectivoEsperado;
        EfectivoContado = efectivoContado;
        Diferencia = efectivoContado - efectivoEsperado;
        TotalVendido = totalVendido;
        MotivoDiferencia = Guardia.TextoOpcional(motivo, "El motivo", 300);
        AutorizadoPor = autorizadoPor;
        CerradoPor = Guardia.Texto(cerradoPor, "Quién cierra", 50);
        CerradoEn = cerradoEn;
        Estado = EstadoTurno.Cerrado;
        _denominaciones.AddRange(conteo.Where(c => c.Cantidad > 0).Select(c => new DenominacionContada(c.Valor, c.Cantidad)));
    }

    /// <param name="efectivoEsperado">Lo calculado por <see cref="CuadreTurno"/>.</param>
    /// <param name="conteo">Conteo por denominación. Si viene vacío, se usa <paramref name="efectivoContadoSinDetalle"/>.</param>
    /// <param name="autorizadoPor">Supervisor que autorizó una diferencia mayor que la tolerancia.</param>
    public void Cerrar(
        decimal efectivoEsperado,
        decimal totalVendido,
        IReadOnlyCollection<ConteoDenominacion> conteo,
        decimal? efectivoContadoSinDetalle,
        decimal tolerancia,
        string? motivo,
        string? autorizadoPor,
        string cerradoPor,
        DateTimeOffset cerradoEn)
    {
        if (!EstaAbierto)
        {
            throw new DominioException("El turno ya está cerrado.");
        }

        if (conteo.Any(c => c.Cantidad < 0 || c.Valor <= 0))
        {
            throw new DominioException("El conteo no puede tener cantidades negativas.");
        }

        var detalle = conteo.Where(c => c.Cantidad > 0).ToList();
        var contado = detalle.Count > 0
            ? detalle.Sum(c => c.Total)
            : efectivoContadoSinDetalle ?? throw new DominioException("Indique el efectivo contado.");

        if (contado < 0)
        {
            throw new DominioException("El efectivo contado no puede ser negativo.");
        }

        var diferencia = contado - efectivoEsperado;
        var limpioMotivo = Guardia.TextoOpcional(motivo, "El motivo", 300);
        if (Math.Abs(diferencia) > tolerancia && (limpioMotivo is null || string.IsNullOrWhiteSpace(autorizadoPor)))
        {
            throw new DominioException(
                $"La diferencia (RD$ {diferencia:N2}) supera la tolerancia de RD$ {tolerancia:N2}: se requiere un motivo y la autorización de un supervisor.");
        }

        EfectivoEsperado = efectivoEsperado;
        EfectivoContado = contado;
        Diferencia = diferencia;
        TotalVendido = totalVendido;
        MotivoDiferencia = limpioMotivo;
        AutorizadoPor = Math.Abs(diferencia) > tolerancia ? autorizadoPor : null;
        CerradoPor = Guardia.Texto(cerradoPor, "Quién cierra", 50);
        CerradoEn = cerradoEn;
        Estado = EstadoTurno.Cerrado;
        _denominaciones.AddRange(detalle.Select(c => new DenominacionContada(c.Valor, c.Cantidad)));
    }
}

/// <summary>Billetes o monedas contados al cerrar (tabla propia).</summary>
public sealed class DenominacionContada : BaseEntity, INoAuditable
{
    private DenominacionContada() { }

    internal DenominacionContada(decimal valor, int cantidad)
    {
        Valor = valor;
        Cantidad = cantidad;
    }

    public decimal Valor { get; private set; }
    public int Cantidad { get; private set; }
}

/// <summary>Entrada, salida o retiro de efectivo durante el turno.</summary>
public sealed class MovimientoCaja : BaseEntity, INoAuditable
{
    private MovimientoCaja() { }

    public MovimientoCaja(
        Guid turnoId, Guid terminalId, TipoMovimientoCaja tipo, decimal monto, string motivo,
        string usuario, string? autorizadoPor, DateTimeOffset fecha, Guid? suplidorId = null)
        : this(Guid.CreateVersion7(), turnoId, terminalId, tipo, monto, motivo, usuario, autorizadoPor, fecha, suplidorId)
    {
    }

    /// <summary>Con el Id del origen: la copia del servidor conserva el Id que generó la caja.</summary>
    public MovimientoCaja(
        Guid id, Guid turnoId, Guid terminalId, TipoMovimientoCaja tipo, decimal monto, string motivo,
        string usuario, string? autorizadoPor, DateTimeOffset fecha, Guid? suplidorId = null)
        : base(id)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new DominioException("Tipo de movimiento de caja no reconocido.");
        }

        if (tipo == TipoMovimientoCaja.PagoSuplidor && (suplidorId is null || suplidorId == Guid.Empty))
        {
            throw new DominioException("Elija el suplidor al que se le paga.");
        }

        SuplidorId = tipo == TipoMovimientoCaja.PagoSuplidor ? suplidorId : null;

        if (monto <= 0)
        {
            throw new DominioException("El monto debe ser mayor que cero.");
        }

        TurnoId = Guardia.Id(turnoId, "El turno");
        TerminalId = Guardia.Id(terminalId, "La caja");
        Tipo = tipo;
        Monto = Catalogo.Montos.Redondear(monto);
        Motivo = Guardia.Texto(motivo, "El motivo", 300);
        Usuario = Guardia.Texto(usuario, "El usuario", 50);
        AutorizadoPor = autorizadoPor;
        Fecha = fecha;
    }

    public Guid TurnoId { get; private set; }
    public Guid TerminalId { get; private set; }

    /// <summary>Suplidor del pago (solo en <see cref="TipoMovimientoCaja.PagoSuplidor"/>).</summary>
    public Guid? SuplidorId { get; private set; }

    public TipoMovimientoCaja Tipo { get; private set; }
    public decimal Monto { get; private set; }
    public string Motivo { get; private set; } = string.Empty;
    public string Usuario { get; private set; } = string.Empty;
    public string? AutorizadoPor { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
}

/// <param name="Transacciones">Cantidad de pagos con ese método.</param>
/// <param name="Monto">Neto cobrado. En efectivo ya se restó el cambio entregado.</param>
public sealed record CobroPorMetodo(MetodoPago Metodo, int Transacciones, decimal Monto);

/// <summary>
/// Cuadre del turno (flujo 3.21):
/// efectivo esperado = fondo + ventas en efectivo (neto de cambio) + abonos en efectivo + entradas
/// − salidas − retiros − reembolsos en efectivo de devoluciones.
/// </summary>
public sealed record CuadreTurno(
    decimal FondoInicial,
    int CantidadVentas,
    IReadOnlyList<CobroPorMetodo> Cobros,
    decimal TotalVendido,
    decimal VentasEfectivo,
    decimal Entradas,
    decimal Salidas,
    decimal Retiros,
    int CantidadRetiros,
    decimal AbonosEfectivo = 0,
    int CantidadAbonos = 0,
    decimal Reembolsos = 0,
    int CantidadDevoluciones = 0,
    decimal PagosSuplidores = 0)
{
    public decimal EfectivoEsperado => FondoInicial + VentasEfectivo + AbonosEfectivo + Entradas - Salidas - Retiros - Reembolsos - PagosSuplidores;

    /// <param name="pagosBrutos">Por método: cantidad y suma de lo entregado (en efectivo incluye el cambio).</param>
    /// <param name="cambioEntregado">Suma del cambio devuelto en las ventas del turno.</param>
    public static CuadreTurno Calcular(
        decimal fondoInicial,
        int cantidadVentas,
        decimal totalVendido,
        IReadOnlyCollection<CobroPorMetodo> pagosBrutos,
        decimal cambioEntregado,
        IReadOnlyCollection<(TipoMovimientoCaja Tipo, decimal Monto)> movimientos,
        decimal abonosEfectivo = 0,
        int cantidadAbonos = 0,
        decimal reembolsosEfectivo = 0,
        int cantidadDevoluciones = 0)
    {
        var cobros = pagosBrutos
            .GroupBy(p => p.Metodo)
            .Select(g => new CobroPorMetodo(
                g.Key,
                g.Sum(p => p.Transacciones),
                g.Sum(p => p.Monto) - (g.Key == MetodoPago.Efectivo ? cambioEntregado : 0)))
            .OrderBy(c => c.Metodo)
            .ToList();

        var efectivo = cobros.FirstOrDefault(c => c.Metodo == MetodoPago.Efectivo)?.Monto ?? 0;

        return new CuadreTurno(
            fondoInicial,
            cantidadVentas,
            cobros,
            totalVendido,
            efectivo,
            movimientos.Where(m => m.Tipo == TipoMovimientoCaja.Entrada).Sum(m => m.Monto),
            movimientos.Where(m => m.Tipo == TipoMovimientoCaja.Salida).Sum(m => m.Monto),
            movimientos.Where(m => m.Tipo == TipoMovimientoCaja.Retiro).Sum(m => m.Monto),
            movimientos.Count(m => m.Tipo == TipoMovimientoCaja.Retiro),
            abonosEfectivo,
            cantidadAbonos,
            reembolsosEfectivo,
            cantidadDevoluciones,
            movimientos.Where(m => m.Tipo == TipoMovimientoCaja.PagoSuplidor).Sum(m => m.Monto));
    }
}
