using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Configuracion;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Velopack;

namespace ConPOS.Caja.Infraestructura.Servicios;

/// <summary>Actualizaciones con Velopack desde la carpeta /actualizaciones del servidor local.</summary>
internal sealed class ActualizadorVelopack(IOptions<OpcionesCaja> opciones, ILogger<ActualizadorVelopack> logger)
    : IActualizadorAplicacion
{
    private readonly Lazy<UpdateManager?> _gestor = new(() => CrearGestor(opciones.Value.UrlActualizaciones, logger));
    private UpdateInfo? _pendiente;

    public bool EstaInstalada => _gestor.Value?.IsInstalled ?? false;

    public async Task<string?> BuscarActualizacionAsync(CancellationToken cancellationToken)
    {
        if (!EstaInstalada)
        {
            return null;
        }

        _pendiente = await _gestor.Value!.CheckForUpdatesAsync();
        return _pendiente?.TargetFullRelease.Version.ToString();
    }

    public async Task DescargarYAplicarAsync(CancellationToken cancellationToken)
    {
        if (_pendiente is null || _gestor.Value is null)
        {
            return;
        }

        logger.LogInformation("Descargando la versión {Version}", _pendiente.TargetFullRelease.Version);
        await _gestor.Value.DownloadUpdatesAsync(_pendiente, cancelToken: cancellationToken);
        _gestor.Value.ApplyUpdatesAndRestart(_pendiente);
    }

    private static UpdateManager? CrearGestor(string? url, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        try
        {
            return new UpdateManager(url);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo iniciar el actualizador con {Url}", url);
            return null;
        }
    }
}
