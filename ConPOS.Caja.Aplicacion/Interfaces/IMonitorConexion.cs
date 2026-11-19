using ConPOS.Caja.Aplicacion.Dtos;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>
/// Estado de conexión compartido por todas las pantallas de la caja.
/// Si varias pantallas piden verificar a la vez, se hace una sola consulta al servidor.
/// </summary>
public interface IMonitorConexion
{
    EstadoConexionDto? Ultimo { get; }

    event Action? Cambio;

    Task<EstadoConexionDto> VerificarAsync(CancellationToken cancellationToken);
}
