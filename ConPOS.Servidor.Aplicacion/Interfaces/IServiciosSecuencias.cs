using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Asignación de secuencia e-NCF (flujo 3.12): rangos DGII, bloques por caja y conciliación.</summary>
public interface ISecuenciaService
{
    // ---- Panel ----
    Task<IReadOnlyList<RangoDto>> ListarRangosAsync(CancellationToken cancellationToken);

    Task<Guid> RegistrarRangoAsync(RegistrarRangoDto dto, CancellationToken cancellationToken);

    /// <summary>Solo se elimina un rango del que todavía no se asignó nada (por ejemplo, cargado por error).</summary>
    Task EliminarRangoAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<AsignacionDto>> ListarAsignacionesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ParametroSecuenciaDto>> ListarParametrosAsync(CancellationToken cancellationToken);

    Task GuardarParametroAsync(GuardarParametroSecuenciaDto dto, CancellationToken cancellationToken);

    /// <summary>Quita el valor propio de una caja: vuelve a usar el general.</summary>
    Task EliminarParametroCajaAsync(TipoComprobanteFiscal tipo, Guid terminalId, CancellationToken cancellationToken);

    Task<AsignacionDto> ConciliarAsync(Guid asignacionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AlertaSecuenciaDto>> ObtenerAlertasAsync(CancellationToken cancellationToken);

    // ---- Caja ----
    Task<SecuenciasCajaDto> ObtenerParaCajaAsync(Guid terminalId, CancellationToken cancellationToken);

    Task<ResultadoSolicitudDto> SolicitarAsync(Guid terminalId, SolicitudSecuenciaDto solicitud, CancellationToken cancellationToken);
}
