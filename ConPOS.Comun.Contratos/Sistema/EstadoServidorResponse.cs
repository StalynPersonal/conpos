namespace ConPOS.Comun.Contratos.Sistema;

/// <summary>Respuesta de GET /api/sistema/estado.</summary>
/// <param name="Version">Versión del servidor.</param>
/// <param name="VersionMinimaCaja">Versión mínima que debe tener una caja para sincronizar.</param>
/// <param name="HoraServidor">Hora UTC del servidor (la caja la usa para detectar desfase de reloj).</param>
/// <param name="Ambiente">Ambiente de ejecución (Desarrollo, Producción...).</param>
public sealed record EstadoServidorResponse(
    string Version,
    string VersionMinimaCaja,
    DateTimeOffset HoraServidor,
    string Ambiente);
