using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Dominio.Repositorios;

/// <summary>Rangos DGII, asignaciones a cajas y parámetros de asignación (flujo 3.12).</summary>
public interface ISecuenciaRepository
{
    Task<IReadOnlyList<RangoSecuencia>> ListarRangosAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RangoSecuencia>> ListarRangosAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken);

    Task<RangoSecuencia?> ObtenerRangoAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Rangos del tipo con números libres, bloqueados (SELECT … FOR UPDATE) hasta el fin de la transacción:
    /// dos cajas que piden a la vez nunca reciben los mismos números. Requiere transacción.
    /// </summary>
    Task<IReadOnlyList<RangoSecuencia>> BloquearRangosLibresAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken);

    /// <summary>
    /// Todos los rangos del tipo, bloqueados (SELECT … FOR UPDATE) hasta el fin de la transacción: serializa
    /// la edición manual del tramo de una caja (asignación directa de Desde/Hasta). Requiere transacción.
    /// </summary>
    Task<IReadOnlyList<RangoSecuencia>> BloquearRangosAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken);

    void AgregarRango(RangoSecuencia rango);

    void EliminarRango(RangoSecuencia rango);

    Task<AsignacionSecuencia?> ObtenerAsignacionAsync(Guid id, CancellationToken cancellationToken);

    Task<AsignacionSecuencia?> ObtenerAsignacionPorSolicitudAsync(Guid solicitudId, CancellationToken cancellationToken);

    /// <summary>Bloque de la caja que contiene el número indicado.</summary>
    Task<AsignacionSecuencia?> ObtenerAsignacionQueContieneAsync(Guid terminalId, TipoComprobanteFiscal tipo, long secuencia, CancellationToken cancellationToken);

    Task<IReadOnlyList<AsignacionSecuencia>> ListarAsignacionesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AsignacionSecuencia>> ListarAsignacionesDeCajaAsync(Guid terminalId, CancellationToken cancellationToken);

    void AgregarAsignacion(AsignacionSecuencia asignacion);

    /// <summary>Solo para bloques inactivos creados a mano que aún no recibió la caja.</summary>
    void EliminarAsignacion(AsignacionSecuencia asignacion);

    Task<IReadOnlyList<ParametroSecuencia>> ListarParametrosAsync(CancellationToken cancellationToken);

    Task<ParametroSecuencia?> ObtenerParametroAsync(TipoComprobanteFiscal tipo, Guid? terminalId, CancellationToken cancellationToken);

    void AgregarParametro(ParametroSecuencia parametro);

    void EliminarParametro(ParametroSecuencia parametro);
}
