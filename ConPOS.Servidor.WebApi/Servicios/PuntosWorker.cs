using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Servicios;

/// <summary>
/// Cada hora recalcula el saldo de puntos de fidelidad con el vencimiento del día (panel > Configuración > Puntos de
/// fidelidad). Los clientes que cambian llegan a las cajas en la próxima sincronización.
/// </summary>
public sealed class PuntosWorker(IServiceScopeFactory alcances, ILogger<PuntosWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var temporizador = new PeriodicTimer(Intervalo);
        do
        {
            try
            {
                await using var alcance = alcances.CreateAsyncScope();
                var cambiados = await alcance.ServiceProvider.GetRequiredService<IClienteService>().ActualizarVencimientoPuntosAsync(stoppingToken);
                if (cambiados > 0)
                {
                    logger.LogInformation("Vencimiento de puntos: {Cantidad} cliente(s) actualizados", cambiados);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error al actualizar el vencimiento de los puntos de fidelidad");
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }
}
