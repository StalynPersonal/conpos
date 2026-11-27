using ConPOS.Comun.Dominio.Inventario;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <param name="CantidadServidor">Último saldo confirmado por el servidor.</param>
/// <param name="MovimientosPendientes">Suma (con signo) de lo hecho en esta caja que el servidor aún no confirmó.</param>
/// <param name="CantidadEstimada">Servidor + pendientes. Es aproximada: otras cajas pueden estar vendiendo sin conexión.</param>
public sealed record ExistenciaLocalDto(decimal CantidadServidor, decimal MovimientosPendientes, decimal CantidadEstimada, DateTimeOffset? ActualizadaEn);

public sealed record MovimientoLocalDto(
    Guid Id,
    Guid ProductoId,
    TipoMovimiento Tipo,
    decimal Cantidad,
    string Referencia,
    string? Usuario,
    DateTimeOffset Fecha);

/// <summary>Producto que quedaría con existencia negativa (en unidad base).</summary>
public sealed record FaltanteExistenciaDto(Guid ProductoId, string Codigo, string Nombre, decimal Requerido, decimal Disponible);

/// <summary>Inventario conocido por la caja (SQLite).</summary>
public interface IInventarioLocal
{
    /// <summary>
    /// Productos que no alcanzan para las cantidades indicadas (unidad base), según la existencia estimada. Los kits se
    /// revisan por sus componentes finales, sumando lo que pidan varias líneas.
    /// </summary>
    Task<IReadOnlyList<FaltanteExistenciaDto>> FaltantesAsync(
        IReadOnlyList<(Guid ProductoId, decimal CantidadBase)> lineas, CancellationToken cancellationToken);

    Task<ExistenciaLocalDto> ObtenerExistenciaAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>Registra un movimiento en el almacén de esta caja; queda pendiente de enviar al servidor.</summary>
    Task RegistrarMovimientoAsync(MovimientoLocalDto movimiento, CancellationToken cancellationToken);

    Task<IReadOnlyList<MovimientoLocalDto>> ObtenerPendientesAsync(int maximo, CancellationToken cancellationToken);
}
