namespace ConPOS.Comun.Contratos.Secuencias;

/// <summary>Bloque de e-NCF asignado en exclusiva a la caja.</summary>
public sealed record AsignacionSecuenciaSync(Guid Id, int Tipo, long Desde, long Hasta, DateOnly Vencimiento);

/// <summary>Parámetros de asignación que aplican a la caja para un tipo de comprobante.</summary>
/// <param name="Umbral">Con esta cantidad restante (o menos) la caja pide otra asignación.</param>
public sealed record ParametroSecuenciaSync(int Tipo, bool Habilitado, int Cantidad, int Umbral);

public sealed record SecuenciasCajaResponse(
    IReadOnlyList<AsignacionSecuenciaSync> Asignaciones,
    IReadOnlyList<ParametroSecuenciaSync> Parametros);

/// <param name="SolicitudId">Lo genera la caja: si repite la solicitud recibe la misma asignación.</param>
/// <param name="Restantes">Números que le quedan a la caja de ese tipo.</param>
public sealed record SolicitarSecuenciaRequest(Guid SolicitudId, int Tipo, long Restantes);

/// <summary>La asignación, o el motivo por el que no se pudo asignar (por ejemplo, no quedan rangos).</summary>
public sealed record SolicitarSecuenciaResponse(AsignacionSecuenciaSync? Asignacion, string? Error);
