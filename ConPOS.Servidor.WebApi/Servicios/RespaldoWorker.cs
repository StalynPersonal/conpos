using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Servicios;

/// <summary>
/// Cada 5 minutos revisa si toca el respaldo del día (flujo 3.23; el servicio decide la hora y los reintentos) y, aparte,
/// copia a disco los e-CF nuevos aceptados para el archivo de conservación.
/// </summary>
public sealed class RespaldoWorker(IServiceScopeFactory alcances, ILogger<RespaldoWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var temporizador = new PeriodicTimer(Intervalo);
        do
        {
            await using var alcance = alcances.CreateAsyncScope();
            await EjecutarAsync(alcance.ServiceProvider.GetRequiredService<IRespaldoService>().EjecutarSiCorrespondeAsync, "el respaldo automático", stoppingToken);
            await EjecutarAsync(alcance.ServiceProvider.GetRequiredService<IArchivoFiscalService>().ArchivarNuevosAsync, "el archivo de e-CF", stoppingToken);
            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
        while (await temporizador.WaitForNextTickAsync(stoppingToken));
    }

    private async Task EjecutarAsync<T>(Func<CancellationToken, Task<T>> tarea, string descripcion, CancellationToken stoppingToken)
    {
        try
        {
            await tarea(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error en {Tarea}", descripcion);
        }
    }
}
