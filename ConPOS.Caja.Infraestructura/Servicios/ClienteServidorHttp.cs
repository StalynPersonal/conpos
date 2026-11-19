using System.Net.Http.Json;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sistema;
using Microsoft.Extensions.Logging;

namespace ConPOS.Caja.Infraestructura.Servicios;

public sealed class ClienteServidorHttp(HttpClient http, ILogger<ClienteServidorHttp> logger) : IClienteServidor
{
    public async Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await http.GetFromJsonAsync<EstadoServidorResponse>(RutasApi.EstadoSistema, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogDebug(ex, "Servidor no disponible en {Url}", http.BaseAddress);
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("El servidor no respondió a tiempo ({Url})", http.BaseAddress);
            return null;
        }
    }
}
