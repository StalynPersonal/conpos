using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Inventario;

namespace ConPOS.Comun.Dominio.Repositorios;

public sealed record FiltroExistencias(string? Texto, Guid? AlmacenId, bool SoloBajoMinimo, bool SoloNegativas, int Pagina, int TamanoPagina);

/// <summary>Fila de existencia con datos del producto para listados.</summary>
public sealed record FilaExistencia(
    Guid ProductoId, string Codigo, string Nombre, Guid UnidadBaseId, decimal StockMinimo,
    Guid AlmacenId, decimal Cantidad, decimal CostoPromedio);

public interface IInventarioRepository
{
    /// <summary>
    /// Devuelve la existencia BLOQUEADA para actualizar (SELECT ... FOR UPDATE) dentro de la transacción
    /// en curso; si no existe la crea. Así dos movimientos simultáneos no se pisan.
    /// </summary>
    Task<Existencia> ObtenerParaActualizarAsync(Guid productoId, Guid almacenId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, decimal>> ObtenerCantidadesAsync(Guid almacenId, IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken);

    /// <summary>Costo promedio de cada producto (el mayor entre los almacenes donde tiene existencia).</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> ObtenerCostosPromedioAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken);

    Task<bool> ExisteMovimientoAsync(Guid movimientoId, CancellationToken cancellationToken);

    /// <summary>Existencia de cada producto sumando todos los almacenes.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> ObtenerCantidadesTotalesAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken);

    /// <summary>Movimientos de componentes que originó una línea de kit (fase 16).</summary>
    Task<IReadOnlyList<MovimientoInventario>> MovimientosDeLineaAsync(Guid lineaId, CancellationToken cancellationToken);

    void AgregarMovimiento(MovimientoInventario movimiento);

    Task<(IReadOnlyList<FilaExistencia> Filas, int Total)> BuscarExistenciasAsync(FiltroExistencias filtro, CancellationToken cancellationToken);

    Task<IReadOnlyList<MovimientoInventario>> KardexAsync(Guid productoId, Guid? almacenId, int maximo, CancellationToken cancellationToken);

    Task<(int BajoMinimo, int Negativas)> ContarAlertasAsync(CancellationToken cancellationToken);
}

public interface IConteoRepository
{
    Task<ConteoInventario?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ConteoInventario>> ListarAsync(int maximo, CancellationToken cancellationToken);
    Task<int> SiguienteNumeroAsync(CancellationToken cancellationToken);
    void Agregar(ConteoInventario conteo);
}

public interface ITransferenciaRepository
{
    Task<Transferencia?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Transferencia>> ListarAsync(int maximo, CancellationToken cancellationToken);
    Task<int> SiguienteNumeroAsync(CancellationToken cancellationToken);
    void Agregar(Transferencia transferencia);
}

public interface IAlmacenConsultaRepository
{
    Task<IReadOnlyList<Almacen>> ListarAsync(CancellationToken cancellationToken);
    Task<Almacen?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Almacen?> ObtenerPrincipalAsync(Guid sucursalId, CancellationToken cancellationToken);
}

/// <summary>Ejecuta varias operaciones en una sola transacción de base de datos.</summary>
public interface ITransaccion
{
    Task<T> EjecutarAsync<T>(Func<CancellationToken, Task<T>> operacion, CancellationToken cancellationToken);
}
