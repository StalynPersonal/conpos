using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Turnos;

public enum EstadoTurno
{
    Abierto = 1,

    /// <summary>El cajero cerró con conteo ciego; queda pendiente de cuadre en el servidor.</summary>
    Cerrado = 2,

    /// <summary>Una persona autorizada concilió el efectivo y los demás métodos en el servidor.</summary>
    Cuadrado = 3,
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

/// <summary>Lo que el cajero declara por forma de pago al cerrar (ciego): lo que el sistema esperaba y lo que contó.</summary>
/// <param name="FormaPagoId">Forma del catálogo (el cuadre es por forma); null = la forma base del tipo.</param>
public sealed record DeclaracionCuadre(MetodoPago Metodo, decimal Esperado, decimal Declarado, Guid? FormaPagoId = null, string? Nombre = null);

/// <summary>
/// Turno de un cajero en una caja: desde la apertura con el fondo inicial hasta el cierre con el cuadre.
/// Una caja tiene a lo sumo un turno abierto.
/// </summary>
public sealed class Turno : BaseEntity, INoAuditable
{
    private readonly List<DenominacionContada> _denominaciones = [];
    private readonly List<CuadreMetodo> _cuadreMetodos = [];

    private Turno() { }

    private Turno(Guid id) : base(id) { }

    public Turno(Guid terminalId, Guid usuarioId, string usuario, string nombreUsuario, decimal fondoInicial, DateTimeOffset abiertoEn,
        long numero = 0, string? codigoCaja = null)
    {
        Abrir(terminalId, usuarioId, usuario, nombreUsuario, fondoInicial, abiertoEn, numero, codigoCaja);
    }

    /// <summary>Copia en el servidor del turno abierto en una caja (mismo Id).</summary>
    public static Turno Replicar(Guid id, Guid terminalId, Guid usuarioId, string usuario, string nombreUsuario, decimal fondoInicial, DateTimeOffset abiertoEn,
        long numero = 0, string? codigoCaja = null)
    {
        var turno = new Turno(id);
        turno.Abrir(terminalId, usuarioId, usuario, nombreUsuario, fondoInicial, abiertoEn, numero, codigoCaja);
        return turno;
    }

    private void Abrir(Guid terminalId, Guid usuarioId, string usuario, string nombreUsuario, decimal fondoInicial, DateTimeOffset abiertoEn,
        long numero, string? codigoCaja)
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
        Numero = numero;
        CodigoCaja = Guardia.TextoOpcional(codigoCaja, "El código de caja", 10);
        Estado = EstadoTurno.Abierto;
    }

    public Guid TerminalId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public string NombreUsuario { get; private set; } = string.Empty;
    public decimal FondoInicial { get; private set; }
    public DateTimeOffset AbiertoEn { get; private set; }
    public EstadoTurno Estado { get; private set; }

    /// <summary>Número correlativo del turno dentro de su caja (asignado localmente al abrir). 0 en turnos antiguos.</summary>
    public long Numero { get; private set; }

    /// <summary>Código de la caja (sucursal + caja, ej. "0101"), para mostrar el turno sin consultar la terminal.</summary>
    public string? CodigoCaja { get; private set; }

    /// <summary>Número legible del turno: "#42".</summary>
    public string NumeroTexto => $"#{Numero}";

    /// <summary>Etiqueta completa del turno: "#42 · Caja 0101" (o solo "#42" si no hay código de caja).</summary>
    public string Etiqueta => CodigoCaja is { Length: > 0 } c ? $"#{Numero} · Caja {c}" : $"#{Numero}";

    public DateTimeOffset? CerradoEn { get; private set; }
    public string? CerradoPor { get; private set; }
    public decimal? EfectivoEsperado { get; private set; }

    /// <summary>Efectivo que contó la persona autorizada al cuadrar en el servidor (no el cajero).</summary>
    public decimal? EfectivoContado { get; private set; }

    /// <summary>Diferencia de efectivo al cuadrar: contado − esperado (negativo es faltante). Se fija en el servidor.</summary>
    public decimal? Diferencia { get; private set; }

    public string? MotivoDiferencia { get; private set; }

    /// <summary>Compatibilidad: autorización del supervisor del flujo anterior (hoy el cuadre se hace por permiso en el servidor).</summary>
    public string? AutorizadoPor { get; private set; }
    public decimal? TotalVendido { get; private set; }

    /// <summary>Persona autorizada que cuadró el turno en el servidor.</summary>
    public string? CuadradoPor { get; private set; }
    public DateTimeOffset? CuadradoEn { get; private set; }

    public IReadOnlyCollection<DenominacionContada> Denominaciones => _denominaciones;

    /// <summary>Cuadre por forma de pago (efectivo, tarjeta, transferencia, cheque). El crédito no se cuadra.</summary>
    public IReadOnlyCollection<CuadreMetodo> CuadreMetodos => _cuadreMetodos;

    public bool EstaAbierto => Estado == EstadoTurno.Abierto;

    /// <summary>Cerrado por el cajero pero todavía sin cuadrar en el servidor.</summary>
    public bool PendienteDeCuadre => Estado == EstadoTurno.Cerrado;

    /// <summary>
    /// El servidor registra el cierre ciego tal como lo mandó la caja (conteo del cajero por denominación y lo
    /// declarado por cada forma de pago). El turno queda <see cref="EstadoTurno.Cerrado"/> (pendiente de cuadre).
    /// </summary>
    public void RegistrarCierreRecibido(
        decimal efectivoEsperado, decimal totalVendido, string cerradoPor, DateTimeOffset cerradoEn,
        IReadOnlyCollection<ConteoDenominacion> conteo, IReadOnlyCollection<DeclaracionCuadre> metodos)
    {
        if (!EstaAbierto)
        {
            return;
        }

        AplicarCierreCiego(efectivoEsperado, totalVendido, conteo, metodos, cerradoPor, cerradoEn);
    }

    /// <summary>
    /// Cierre ciego en la caja: el cajero cuenta el efectivo por denominación y declara lo recibido por cada
    /// forma de pago, SIN ver lo esperado ni la diferencia. No valida tolerancia ni pide autorización: eso se
    /// hace al cuadrar en el servidor (<see cref="Cuadrar"/>).
    /// </summary>
    /// <param name="efectivoEsperado">Lo calculado por <see cref="CuadreTurno"/> (se guarda, no se muestra al cajero).</param>
    /// <param name="metodos">Esperado y declarado por forma de pago (efectivo incluido).</param>
    public void Cerrar(
        decimal efectivoEsperado,
        decimal totalVendido,
        IReadOnlyCollection<ConteoDenominacion> conteo,
        IReadOnlyCollection<DeclaracionCuadre> metodos,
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

        AplicarCierreCiego(efectivoEsperado, totalVendido, conteo, metodos, cerradoPor, cerradoEn);
    }

    private void AplicarCierreCiego(
        decimal efectivoEsperado, decimal totalVendido, IReadOnlyCollection<ConteoDenominacion> conteo,
        IReadOnlyCollection<DeclaracionCuadre> metodos, string cerradoPor, DateTimeOffset cerradoEn)
    {
        EfectivoEsperado = efectivoEsperado;
        TotalVendido = totalVendido;
        CerradoPor = Guardia.Texto(cerradoPor, "Quién cierra", 50);
        CerradoEn = cerradoEn;
        Estado = EstadoTurno.Cerrado;
        _denominaciones.AddRange(conteo.Where(c => c.Cantidad > 0).Select(c => new DenominacionContada(c.Valor, c.Cantidad)));
        foreach (var m in metodos)
        {
            if (m.Esperado < 0 || m.Declarado < 0)
            {
                throw new DominioException("Los montos del cuadre no pueden ser negativos.");
            }

            _cuadreMetodos.Add(new CuadreMetodo(Id, m.Metodo, m.Esperado, m.Declarado, m.FormaPagoId, m.Nombre));
        }
    }

    /// <summary>
    /// Cuadre en el servidor: una persona autorizada (por permiso) cuenta de verdad cada forma de pago. Fija
    /// el contado y la diferencia por método; exige un motivo si alguna diferencia supera su tolerancia. El
    /// turno pasa a <see cref="EstadoTurno.Cuadrado"/>.
    /// </summary>
    public void Cuadrar(
        IReadOnlyCollection<(MetodoPago Metodo, decimal Contado)> conteos,
        IReadOnlyDictionary<MetodoPago, decimal> tolerancias,
        string? motivo,
        string cuadradoPor,
        DateTimeOffset cuadradoEn) =>
        Cuadrar(conteos.Select(c => (FormaPago.IdBase(c.Metodo), c.Contado)).ToList(), tolerancias, motivo, cuadradoPor, cuadradoEn);

    /// <param name="conteos">Lo contado por cada forma de pago del cuadre (las que falten cuentan como 0).</param>
    /// <param name="tolerancias">Por tipo: toda forma de ese tipo usa esa tolerancia (el efectivo, la de la empresa).</param>
    public void Cuadrar(
        IReadOnlyCollection<(Guid FormaPagoId, decimal Contado)> conteos,
        IReadOnlyDictionary<MetodoPago, decimal> tolerancias,
        string? motivo,
        string cuadradoPor,
        DateTimeOffset cuadradoEn)
    {
        if (Estado != EstadoTurno.Cerrado)
        {
            throw new DominioException("El turno no está pendiente de cuadre.");
        }

        var limpioMotivo = Guardia.TextoOpcional(motivo, "El motivo", 300);
        var hayDiferencia = false;
        foreach (var cm in _cuadreMetodos)
        {
            var contado = conteos.Where(c => c.FormaPagoId == cm.Forma).Select(c => (decimal?)c.Contado).FirstOrDefault() ?? 0m;
            if (contado < 0)
            {
                throw new DominioException("El monto contado no puede ser negativo.");
            }

            cm.Conciliar(contado);
            var tolerancia = tolerancias.TryGetValue(cm.Metodo, out var t) ? t : 0m;
            if (Math.Abs(cm.Diferencia!.Value) > tolerancia)
            {
                hayDiferencia = true;
            }
        }

        if (hayDiferencia && string.IsNullOrWhiteSpace(limpioMotivo))
        {
            throw new DominioException("Hay diferencias que superan la tolerancia: escriba el motivo del cuadre.");
        }

        var efectivo = _cuadreMetodos.FirstOrDefault(c => c.Metodo == MetodoPago.Efectivo);
        EfectivoContado = efectivo?.Contado;
        Diferencia = efectivo?.Diferencia;
        MotivoDiferencia = limpioMotivo;
        CuadradoPor = Guardia.Texto(cuadradoPor, "Quién cuadra", 50);
        CuadradoEn = cuadradoEn;
        Estado = EstadoTurno.Cuadrado;
    }
}

/// <summary>
/// Cuadre de una forma de pago del turno: lo que el sistema esperaba, lo que declaró el cajero (ciego) y
/// lo que contó la persona autorizada en el servidor. El crédito no se cuadra (es cuenta por cobrar).
/// </summary>
public sealed class CuadreMetodo : BaseEntity, INoAuditable
{
    private CuadreMetodo() { }

    internal CuadreMetodo(Guid turnoId, MetodoPago metodo, decimal esperado, decimal declarado, Guid? formaPagoId = null, string? nombre = null)
    {
        TurnoId = turnoId;
        Metodo = metodo;
        FormaPagoId = FormaPago.FormaDe(formaPagoId, metodo);
        Nombre = FormaPago.NombreDe(nombre, metodo);
        Esperado = Catalogo.Montos.Redondear(esperado);
        Declarado = Catalogo.Montos.Redondear(declarado);
    }

    public Guid TurnoId { get; private set; }

    /// <summary>Tipo de la forma de pago.</summary>
    public MetodoPago Metodo { get; private set; }

    /// <summary>Forma del catálogo; null en cuadres anteriores al catálogo (= forma base del tipo).</summary>
    public Guid? FormaPagoId { get; private set; }

    public string? Nombre { get; private set; }

    /// <summary>La forma de este renglón (la base del tipo si es un cuadre anterior al catálogo).</summary>
    public Guid Forma => FormaPago.FormaDe(FormaPagoId, Metodo);

    public string NombreForma => FormaPago.NombreDe(Nombre, Metodo);

    /// <summary>Lo que el sistema registró para ese método (ventas + abonos; en efectivo con fondo y movimientos).</summary>
    public decimal Esperado { get; private set; }

    /// <summary>Lo que el cajero declaró al cerrar (conteo ciego).</summary>
    public decimal Declarado { get; private set; }

    /// <summary>Lo que la persona autorizada contó al cuadrar en el servidor.</summary>
    public decimal? Contado { get; private set; }

    /// <summary>Contado − esperado (negativo = faltante). Se fija al cuadrar.</summary>
    public decimal? Diferencia { get; private set; }

    internal void Conciliar(decimal contado)
    {
        Contado = Catalogo.Montos.Redondear(contado);
        Diferencia = Contado - Esperado;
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
/// <param name="FormaPagoId">Forma del catálogo; null = la forma base del tipo (datos anteriores al catálogo).</param>
public sealed record CobroPorMetodo(MetodoPago Metodo, int Transacciones, decimal Monto, Guid? FormaPagoId = null, string? Nombre = null)
{
    public Guid Forma => FormaPago.FormaDe(FormaPagoId, Metodo);

    public string NombreForma => FormaPago.NombreDe(Nombre, Metodo);
}

/// <summary>Una forma de pago que se cuadra en el turno, con lo que el sistema espera de ella.</summary>
public sealed record FormaEsperada(Guid FormaPagoId, MetodoPago Metodo, string Nombre, decimal Esperado);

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
    decimal PagosSuplidores = 0,
    IReadOnlyList<CobroPorMetodo>? AbonosOtrosMetodos = null)
{
    public decimal EfectivoEsperado => FondoInicial + VentasEfectivo + AbonosEfectivo + Entradas - Salidas - Retiros - Reembolsos - PagosSuplidores;

    /// <summary>Lo que debe haber de un tipo (todas sus formas): el efectivo de la gaveta, o lo cobrado en ventas más los abonos.</summary>
    public decimal EsperadoDe(MetodoPago metodo) => metodo == MetodoPago.Efectivo
        ? EfectivoEsperado
        : Cobros.Where(c => c.Metodo == metodo).Sum(c => c.Monto)
          + (AbonosOtrosMetodos?.Where(a => a.Metodo == metodo).Sum(a => a.Monto) ?? 0m);

    /// <summary>Lo que debe haber de una forma de pago del catálogo (ventas más abonos con esa forma).</summary>
    public decimal EsperadoDe(Guid formaPagoId) =>
        Cobros.Where(c => c.Forma == formaPagoId).Sum(c => c.Monto)
        + (AbonosOtrosMetodos?.Where(a => a.Forma == formaPagoId).Sum(a => a.Monto) ?? 0m);

    /// <summary>
    /// Formas de tarjeta, transferencia y cheque con cobros en el turno (lo que el cajero debe declarar además del
    /// efectivo). El crédito y la nota de crédito no se cuadran.
    /// </summary>
    public IReadOnlyList<FormaEsperada> FormasACuadrar() =>
        Cobros.Concat(AbonosOtrosMetodos ?? [])
            .Where(c => FormaPago.PermiteVarias(c.Metodo))
            .GroupBy(c => c.Forma)
            .Select(g => new FormaEsperada(g.Key, g.First().Metodo, g.First().NombreForma, EsperadoDe(g.Key)))
            .OrderBy(f => f.Metodo).ThenBy(f => f.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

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
        int cantidadDevoluciones = 0,
        IReadOnlyCollection<CobroPorMetodo>? abonosOtrosMetodos = null)
    {
        // Por forma de pago. El efectivo es una sola forma: a él se le resta el cambio entregado.
        var cobros = pagosBrutos
            .GroupBy(p => (p.Metodo, p.Forma))
            .Select(g => new CobroPorMetodo(
                g.Key.Metodo,
                g.Sum(p => p.Transacciones),
                g.Sum(p => p.Monto),
                g.Key.Forma,
                g.First().NombreForma))
            .OrderBy(c => c.Metodo).ThenBy(c => c.NombreForma, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var primerEfectivo = cobros.FindIndex(c => c.Metodo == MetodoPago.Efectivo);
        if (primerEfectivo >= 0)
        {
            cobros[primerEfectivo] = cobros[primerEfectivo] with { Monto = cobros[primerEfectivo].Monto - cambioEntregado };
        }

        var efectivo = cobros.Where(c => c.Metodo == MetodoPago.Efectivo).Sum(c => c.Monto);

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
            movimientos.Where(m => m.Tipo == TipoMovimientoCaja.PagoSuplidor).Sum(m => m.Monto),
            abonosOtrosMetodos?.Where(a => a.Metodo != MetodoPago.Efectivo)
                .GroupBy(a => (a.Metodo, a.Forma))
                .Select(g => new CobroPorMetodo(g.Key.Metodo, g.Sum(a => a.Transacciones), g.Sum(a => a.Monto), g.Key.Forma, g.First().NombreForma))
                .OrderBy(a => a.Metodo)
                .ToList());
    }
}
