using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Sincronizacion;

public enum EstadoOperacionRecibida
{
    Procesada = 1,

    /// <summary>Una regla de negocio la rechazó: no se reintenta y queda a la vista del administrador.</summary>
    Rechazada = 2,
}

/// <summary>Tipos de operación que una caja envía al servidor (outbox → inbox).</summary>
public static class TiposOperacion
{
    public const string TurnoAbierto = "TurnoAbierto";
    public const string Venta = "Venta";
    public const string MovimientoCaja = "MovimientoCaja";
    public const string TurnoCerrado = "TurnoCerrado";
    public const string Abono = "Abono";
    public const string Cotizacion = "Cotizacion";
    public const string Devolucion = "Devolucion";
    public const string Conduce = "Conduce";
    public const string CotizacionAnulada = "CotizacionAnulada";
    public const string ClienteNuevo = "ClienteNuevo";

    /// <summary>Nombre para mostrar en pantalla (el tipo interno, como "TurnoCerrado", no se enseña al usuario).</summary>
    public static string Nombre(string tipo) => tipo switch
    {
        TurnoAbierto => "Apertura de turno",
        Venta => "Venta",
        MovimientoCaja => "Movimiento de efectivo",
        TurnoCerrado => "Cierre de turno",
        Abono => "Abono de cliente",
        Cotizacion => "Cotización",
        Devolucion => "Devolución",
        Conduce => "Conduce",
        CotizacionAnulada => "Anulación de cotización",
        ClienteNuevo => "Cliente nuevo",
        _ => tipo,
    };
}

/// <summary>
/// Inbox del servidor: cada operación recibida de una caja, con el Id que generó la caja.
/// Si la operación llega otra vez (reintento), ya está aquí y no se procesa de nuevo.
/// </summary>
public sealed class OperacionRecibida : BaseEntity, INoAuditable
{
    private OperacionRecibida() { }

    private OperacionRecibida(Guid id) : base(id) { }

    public Guid TerminalId { get; private set; }
    public long Secuencia { get; private set; }
    public string Tipo { get; private set; } = string.Empty;
    public Guid EntidadId { get; private set; }
    public DateTimeOffset FechaOperacion { get; private set; }
    public DateTimeOffset RecibidaEn { get; private set; }
    public EstadoOperacionRecibida Estado { get; private set; }
    public string? Error { get; private set; }

    /// <summary>La rechazó un error técnico (no una regla de negocio): se guardó con sus datos para reprocesarla.</summary>
    public bool ErrorTecnico { get; private set; }

    /// <summary>La operación tal como llegó de la caja (JSON), solo en las apartadas por error técnico.</summary>
    public string? Datos { get; private set; }

    public DateTimeOffset? ReprocesadaEn { get; private set; }
    public string? ReprocesadaPor { get; private set; }

    /// <summary>
    /// Error técnico: la operación queda apartada (para la caja, rechazada) y la sincronización sigue con las demás. Cuando
    /// se corrige la causa, se reprocesa desde el panel.
    /// </summary>
    public static OperacionRecibida Apartada(
        Guid id, Guid terminalId, long secuencia, string tipo, Guid entidadId, DateTimeOffset fecha, DateTimeOffset ahora, string error, string datos)
    {
        var operacion = Rechazada(id, terminalId, secuencia, tipo, entidadId, fecha, ahora, error);
        operacion.ErrorTecnico = true;
        operacion.Datos = datos;
        return operacion;
    }

    /// <summary>Se reprocesó con éxito: la caja la recibe como "ya recibida" la próxima vez que pregunte.</summary>
    public void MarcarReprocesada(Guid entidadId, DateTimeOffset ahora, string usuario)
    {
        if (!ErrorTecnico || Estado != EstadoOperacionRecibida.Rechazada)
        {
            throw new Excepciones.DominioException("Solo se reprocesa una operación apartada por un error técnico.");
        }

        EntidadId = entidadId;
        Estado = EstadoOperacionRecibida.Procesada;
        ReprocesadaEn = ahora;
        ReprocesadaPor = usuario;
    }

    /// <summary>El reintento volvió a fallar.</summary>
    public void RegistrarFallo(string error) => Error = error.Length > 500 ? error[..500] : error;

    public static OperacionRecibida Procesada(Guid id, Guid terminalId, long secuencia, string tipo, Guid entidadId, DateTimeOffset fecha, DateTimeOffset ahora) =>
        new(id)
        {
            TerminalId = terminalId, Secuencia = secuencia, Tipo = tipo, EntidadId = entidadId, FechaOperacion = fecha,
            RecibidaEn = ahora, Estado = EstadoOperacionRecibida.Procesada,
        };

    public static OperacionRecibida Rechazada(
        Guid id, Guid terminalId, long secuencia, string tipo, Guid entidadId, DateTimeOffset fecha, DateTimeOffset ahora, string error) =>
        new(id)
        {
            TerminalId = terminalId, Secuencia = secuencia, Tipo = tipo, EntidadId = entidadId, FechaOperacion = fecha,
            RecibidaEn = ahora, Estado = EstadoOperacionRecibida.Rechazada, Error = error.Length > 500 ? error[..500] : error,
        };
}
