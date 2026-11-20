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

    /// <summary>Guarda las asignaciones nuevas. Las que ya tiene no se tocan (la caja lleva su consumo).</summary>
    Task<int> GuardarAsignacionesAsync(IReadOnlyList<AsignacionSecuenciaSync> asignaciones, CancellationToken cancellationToken);

    /// <summary>Último número usado de cada bloque, para el latido.</summary>
    Task<IReadOnlyList<ConsumoSecuenciaSync>> ObtenerConsumoAsync(CancellationToken cancellationToken);
}
