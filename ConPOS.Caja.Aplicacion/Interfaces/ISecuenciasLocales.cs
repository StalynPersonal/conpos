using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>e-NCF disponibles de un tipo en esta caja.</summary>
/// <param name="ProximoENcf">El que tomará la próxima venta de ese tipo, o null si no quedan.</param>
/// <param name="Vence">Vencimiento del bloque que se está usando.</param>
public sealed record SecuenciaDisponibleDto(TipoComprobanteFiscal Tipo, long Restantes, string? ProximoENcf, DateOnly? Vence);

/// <summary>Bloques de e-NCF de la caja en SQLite (la venta los consume en <see cref="IPosLocal.GuardarVentaAsync"/>).</summary>
public interface ISecuenciasLocales
{
    /// <summary>Lo disponible hoy por tipo (solo bloques vigentes y con números).</summary>
    Task<IReadOnlyList<SecuenciaDisponibleDto>> ResumirAsync(CancellationToken cancellationToken);

    Task<long> ContarRestantesAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken);

    /// <summary>
    /// Guarda las asignaciones nuevas. En las que ya tiene, la caja lleva su consumo, pero nunca queda por detrás del último
    /// número que el servidor sabe usado (caso de una caja restaurada desde un respaldo).
    /// </summary>
    Task<int> GuardarAsignacionesAsync(IReadOnlyList<AsignacionSecuenciaSync> asignaciones, CancellationToken cancellationToken);

    /// <summary>
    /// La caja ya recibió del servidor el estado de todos sus bloques y sus últimos consecutivos: si se había restaurado,
    /// vuelve a emitir, y nunca numera por debajo de lo que el servidor ya tiene.
    /// </summary>
    Task ConfirmarAlDiaAsync(NumerosCajaSync? ultimosNumeros, CancellationToken cancellationToken);

    /// <summary>Último número usado de cada bloque, para el latido.</summary>
    Task<IReadOnlyList<ConsumoSecuenciaSync>> ObtenerConsumoAsync(CancellationToken cancellationToken);
}
