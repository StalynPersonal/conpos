using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Servicios;

/// <summary>Cada 5 minutos revisa si toca el respaldo del día (flujo 3.23); el servicio decide la hora y los reintentos.</summary>
public sealed class RespaldoWorker(IServiceScopeFactory alcances, ILogger<RespaldoWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var temporizador = new PeriodicTimer(Intervalo);
        do
        {
            try
            {
                await using var alcance = alcances.CreateAsyncScope();
                await alcance.ServiceProvider.GetRequiredService<IRespaldoService>().EjecutarSiCorrespondeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error en el respaldo automático");
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }
}
