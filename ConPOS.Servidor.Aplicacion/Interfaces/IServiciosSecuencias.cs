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

    /// <summary>
    /// Corrige un rango mal digitado (desde, hasta, vencimiento). El rango corregido debe seguir cubriendo las
    /// secuencias ya asignadas a cajas y los números anulados, y no solaparse con otro rango del mismo tipo.
    /// </summary>
    Task EditarRangoAsync(EditarRangoDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<AsignacionDto>> ListarAsignacionesAsync(CancellationToken cancellationToken);

    /// <summary>Comprobantes de una caja (todos los tipos admitidos): el tramo editable, los congelados y los rangos vigentes.</summary>
    Task<IReadOnlyList<ComprobanteCajaDto>> ListarComprobantesDeCajaAsync(Guid terminalId, CancellationToken cancellationToken);

    /// <summary>Fija o amplía a mano el tramo [Desde, Hasta] de un comprobante en una caja (dentro de un rango DGII vigente y sin solape).</summary>
    Task<ComprobanteCajaDto> GuardarComprobanteDeCajaAsync(GuardarComprobanteCajaDto dto, CancellationToken cancellationToken);

    /// <summary>Quita el tramo de un comprobante en una caja (solo si no emitió ninguno).</summary>
    Task QuitarComprobanteDeCajaAsync(Guid terminalId, TipoComprobanteFiscal tipo, CancellationToken cancellationToken);

    Task<AsignacionDto> ConciliarAsync(Guid asignacionId, CancellationToken cancellationToken);

    /// <summary>Asigna a mano un bloque a una caja: toma números del pool pero nace inactivo (la caja no lo recibe hasta activarlo).</summary>
    Task<AsignacionDto> CrearAsignacionManualAsync(CrearAsignacionManualDto dto, CancellationToken cancellationToken);

    /// <summary>Activa un bloque inactivo: la caja lo recibe en su próxima sincronización.</summary>
    Task ActivarAsignacionAsync(Guid asignacionId, CancellationToken cancellationToken);

    /// <summary>Elimina un bloque inactivo; sus números vuelven al pool si es la cola del rango.</summary>
    Task EliminarAsignacionInactivaAsync(Guid asignacionId, CancellationToken cancellationToken);

    /// <summary>Cambia la cantidad de un bloque inactivo (solo si es la cola del rango).</summary>
    Task<AsignacionDto> EditarAsignacionInactivaAsync(EditarAsignacionDto dto, CancellationToken cancellationToken);

    /// <summary>Mueve las últimas secuencias sin usar de un bloque a otra caja, como bloque inactivo en el destino.</summary>
    Task MoverRestantesAsync(MoverRestantesDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<AlertaSecuenciaDto>> ObtenerAlertasAsync(CancellationToken cancellationToken);

    // ---- Caja ----
    Task<SecuenciasCajaDto> ObtenerParaCajaAsync(Guid terminalId, CancellationToken cancellationToken);

    Task<ResultadoSolicitudDto> SolicitarAsync(Guid terminalId, SolicitudSecuenciaDto solicitud, CancellationToken cancellationToken);
}
