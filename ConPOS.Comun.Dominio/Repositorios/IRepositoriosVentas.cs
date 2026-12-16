using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Repositorios;

/// <summary>Ventas por caja en un período (para el dashboard).</summary>
public sealed record VentasPorCaja(int NumeroCaja, int Cantidad, decimal Total);

/// <summary>Un movimiento de puntos de fidelidad de un cliente (venta o abono que los ganó).</summary>
public sealed record MovimientoPuntos(DateTimeOffset Fecha, string Concepto, string Documento, int Puntos);

public interface IVentaRepository
{
    /// <summary>
    /// Totales de puntos por cliente (de uno, o de todos los que tienen movimientos). <paramref name="corte"/> y
    /// <paramref name="aviso"/>: instantes para contar lo ganado antes (vencimiento); null = no vencen.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Clientes.TotalesPuntos>> TotalesPuntosAsync(
        Guid? clienteId, DateTimeOffset? corte, DateTimeOffset? aviso, CancellationToken cancellationToken);

    /// <summary>Historial de puntos del cliente, del más nuevo al más viejo.</summary>
    Task<IReadOnlyList<MovimientoPuntos>> ListarPuntosAsync(Guid clienteId, int maximo, CancellationToken cancellationToken);

    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> ExisteENcfAsync(string encf, CancellationToken cancellationToken);

    /// <summary>Venta con sus líneas y pagos (sin seguimiento de cambios).</summary>
    Task<Venta?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    Task<Venta?> ObtenerPorENcfAsync(string encf, CancellationToken cancellationToken);

    /// <summary>Lo pagado con la nota de crédito <paramref name="encfNota"/> en ventas de cajas distintas de <paramref name="excluirTerminalId"/>.</summary>
    Task<decimal> UsadoComoPagoAsync(string encfNota, Guid excluirTerminalId, CancellationToken cancellationToken);

    void Agregar(Venta venta);
    Task<IReadOnlyList<VentasPorCaja>> ResumirAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<Venta>> ListarRecientesAsync(int maximo, CancellationToken cancellationToken);
}

public interface ITurnoRepository
{
    Task<Turno?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>El turno con su cuadre por forma de pago cargado (para cuadrarlo en el servidor).</summary>
    Task<Turno?> ObtenerConCuadreAsync(Guid id, CancellationToken cancellationToken);

    void Agregar(Turno turno);
}

public interface IMovimientoCajaRepository
{
    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(MovimientoCaja movimiento);
}

public interface ISincronizacionRepository
{
    /// <summary>Últimos consecutivos recibidos de la caja identificada por su código (sucursal + número): persiste tras reinstalar.</summary>
    Task<UltimosNumerosCaja> UltimosNumerosAsync(string codigoCaja, CancellationToken cancellationToken);

    /// <summary>
    /// Candado global de la transacción en curso (pg_advisory_xact_lock): las operaciones de las cajas
    /// se procesan de a una y en el mismo orden en que toman versión.
    /// </summary>
    Task BloquearAsync(CancellationToken cancellationToken);

    Task<OperacionRecibida?> ObtenerOperacionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Con seguimiento de cambios (para reprocesarla).</summary>
    Task<OperacionRecibida?> ObtenerOperacionParaActualizarAsync(Guid id, CancellationToken cancellationToken);

    void AgregarOperacion(OperacionRecibida operacion);

    /// <summary>Entidades con ChangeVersion mayor que <paramref name="desde"/>, en orden de versión (incluye borradas).</summary>
    Task<IReadOnlyList<T>> CambiosAsync<T>(long desde, int limite, CancellationToken cancellationToken) where T : EntidadSincronizable;

    Task<IReadOnlyList<Existencia>> CambiosExistenciasAsync(Guid almacenId, long desde, int limite, CancellationToken cancellationToken);

    /// <summary>Operaciones rechazadas por caja.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ContarRechazadasAsync(CancellationToken cancellationToken);

    /// <summary>Las rechazadas (de negocio o técnicas), las más recientes primero.</summary>
    Task<IReadOnlyList<OperacionRecibida>> ListarRechazadasAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>Descarta lo que quedó en memoria de una operación fallida (la transacción ya se deshizo).</summary>
    void DescartarCambios();
}
