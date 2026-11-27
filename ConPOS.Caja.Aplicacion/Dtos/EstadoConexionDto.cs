namespace ConPOS.Caja.Aplicacion.Dtos;

/// <param name="ServidorDisponible">Si el servidor respondió.</param>
/// <param name="VersionLocal">Versión de esta caja.</param>
/// <param name="VersionServidor">Versión del servidor, si respondió.</param>
/// <param name="RequiereActualizacion">La caja es más vieja que la versión mínima que exige el servidor.</param>
/// <param name="DesfaseReloj">Hora de la caja menos hora del servidor (positivo = la caja va adelantada).</param>
/// <param name="VerificadoEn">Momento de la verificación (hora de la caja).</param>
public sealed record EstadoConexionDto(
    bool ServidorDisponible,
    string VersionLocal,
    string? VersionServidor,
    bool RequiereActualizacion,
    TimeSpan? DesfaseReloj,
    DateTimeOffset VerificadoEn)
{
    /// <summary>Más que esto entre la hora de la caja y la del servidor: no se emiten comprobantes fiscales.</summary>
    public static readonly TimeSpan DesfaseMaximo = TimeSpan.FromMinutes(5);

    public bool RelojDesfasado(TimeSpan maximo) => DesfaseReloj is { } desfase && desfase.Duration() > maximo;
}
