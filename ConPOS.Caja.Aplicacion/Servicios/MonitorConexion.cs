using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Aplicacion.Servicios;

public sealed class MonitorConexion(IEstadoConexionService estadoConexion) : IMonitorConexion
{
    private readonly Lock _bloqueo = new();
    private Task<EstadoConexionDto>? _enCurso;

    public EstadoConexionDto? Ultimo { get; private set; }

    public event Action? Cambio;

    public Task<EstadoConexionDto> VerificarAsync(CancellationToken cancellationToken)
    {
        lock (_bloqueo)
        {
            if (_enCurso is { IsCompleted: false })
            {
                return _enCurso;
            }

            _enCurso = VerificarInternoAsync(cancellationToken);
            return _enCurso;
        }
    }

    private async Task<EstadoConexionDto> VerificarInternoAsync(CancellationToken cancellationToken)
    {
        var estado = await estadoConexion.VerificarAsync(cancellationToken);
        Ultimo = estado;
        Cambio?.Invoke();
        return estado;
    }
}
