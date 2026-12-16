namespace ConPOS.Comun.Contratos.Secuencias;

/// <summary>Bloque de e-NCF asignado en exclusiva a la caja.</summary>
/// <param name="UltimaUsada">Último número que el servidor sabe usado: la caja nunca vuelve a emitir desde uno anterior.</param>
public sealed record AsignacionSecuenciaSync(Guid Id, int Tipo, long Desde, long Hasta, DateOnly Vencimiento, long? UltimaUsada = null);

/// <summary>Parámetros de asignación que aplican a la caja para un tipo de comprobante.</summary>
/// <param name="Umbral">Con esta cantidad restante (o menos) la caja pide otra asignación.</param>
public sealed record ParametroSecuenciaSync(int Tipo, bool Habilitado, int Cantidad, int Umbral);

/// <param name="UltimosNumeros">Último consecutivo de cada documento que el servidor recibió de esta caja.</param>
public sealed record SecuenciasCajaResponse(
    IReadOnlyList<AsignacionSecuenciaSync> Asignaciones,
    IReadOnlyList<ParametroSecuenciaSync> Parametros,
    NumerosCajaSync? UltimosNumeros = null);

public sealed record NumerosCajaSync(long Venta, long Abono, long Cotizacion, long Devolucion, long Turno, long Conduce = 0);

/// <param name="SolicitudId">Lo genera la caja: si repite la solicitud recibe la misma asignación.</param>
/// <param name="Restantes">Números que le quedan a la caja de ese tipo.</param>
public sealed record SolicitarSecuenciaRequest(Guid SolicitudId, int Tipo, long Restantes);

/// <summary>La asignación, o el motivo por el que no se pudo asignar (por ejemplo, no quedan rangos).</summary>
public sealed record SolicitarSecuenciaResponse(AsignacionSecuenciaSync? Asignacion, string? Error);
