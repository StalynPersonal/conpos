using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Servicios;

/// <summary>
/// Envío a la DGII en segundo plano: cada <c>Fiscal:IntervaloSegundos</c> envía lo pendiente, consulta los
/// TrackId en proceso y envía las anulaciones. Solo actúa si el envío está activo en Configuración fiscal.
/// </summary>
public sealed class EnvioFiscalWorker(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<EnvioFiscalWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalo = TimeSpan.FromSeconds(Math.Max(5, configuracion.GetValue("Fiscal:IntervaloSegundos", 30)));
        using var temporizador = new PeriodicTimer(intervalo);
        do
        {
            try
            {
                await using var alcance = alcances.CreateAsyncScope();
                var resultado = await alcance.ServiceProvider.GetRequiredService<IFacturacionService>().ProcesarPendientesAsync(stoppingToken);
                if (resultado.Enviados + resultado.Consultados + resultado.Anulaciones > 0)
                {
                    logger.LogInformation("DGII: {Enviados} enviados, {Consultados} consultados, {Anulaciones} anulaciones",
                        resultado.Enviados, resultado.Consultados, resultado.Anulaciones);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error en el envío de comprobantes a la DGII");
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }
}
