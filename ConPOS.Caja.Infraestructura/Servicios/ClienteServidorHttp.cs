using System.Net.Http.Json;
using System.Text.Json;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Comun.Contratos.Terminales;
using Microsoft.Extensions.Logging;

namespace ConPOS.Caja.Infraestructura.Servicios;

public sealed class ClienteServidorHttp(HttpClient http, IUbicacionServidor ubicacion, ILogger<ClienteServidorHttp> logger)
    : IClienteServidor
{
    private const string SinConexion = "No se pudo conectar con el servidor. Revise la dirección y que el servidor esté encendido.";

    public async Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken)
    {
        if (ubicacion.Url is not { } servidor)
        {
            return null;
        }

        try
        {
            return await http.GetFromJsonAsync<EstadoServidorResponse>(new Uri(servidor, RutasApi.EstadoSistema), cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogDebug(ex, "Servidor no disponible en {Url}", servidor);
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("El servidor no respondió a tiempo ({Url})", servidor);
            return null;
        }
    }

    public Task<ResultadoServidor<RegistrarTerminalResponse>> RegistrarAsync(
        Uri servidor, RegistrarTerminalRequest solicitud, CancellationToken cancellationToken) =>
        EnviarAsync<RegistrarTerminalResponse>(new Uri(servidor, RutasApi.RegistrarTerminal), solicitud, cancellationToken);

    public Task<ResultadoServidor<TokenTerminalResponse>> ObtenerTokenAsync(TokenTerminalRequest solicitud, CancellationToken cancellationToken) =>
        ubicacion.Url is { } servidor
            ? EnviarAsync<TokenTerminalResponse>(new Uri(servidor, RutasApi.TokenTerminal), solicitud, cancellationToken)
            : Task.FromResult(new ResultadoServidor<TokenTerminalResponse>(null, "La caja no tiene servidor configurado."));

    private async Task<ResultadoServidor<T>> EnviarAsync<T>(Uri destino, object cuerpo, CancellationToken cancellationToken) where T : class
    {
        try
        {
            using var respuesta = await http.PostAsJsonAsync(destino, cuerpo, cancellationToken);
            if (respuesta.IsSuccessStatusCode)
            {
                return new ResultadoServidor<T>(await respuesta.Content.ReadFromJsonAsync<T>(cancellationToken), null);
            }

            return new ResultadoServidor<T>(null, await LeerErrorAsync(respuesta, cancellationToken));
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Error al contactar {Destino}", destino);
            return new ResultadoServidor<T>(null, SinConexion);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ResultadoServidor<T>(null, SinConexion);
        }
    }

    /// <summary>El servidor responde errores como ProblemDetails: se muestra el detalle al usuario.</summary>
    private static async Task<string> LeerErrorAsync(HttpResponseMessage respuesta, CancellationToken cancellationToken)
    {
        try
        {
            var problema = await respuesta.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            foreach (var campo in new[] { "detail", "title" })
            {
                if (problema.TryGetProperty(campo, out var valor) && valor.GetString() is { Length: > 0 } texto)
                {
                    return texto;
                }
            }
        }
        catch (JsonException)
        {
        }

        return $"El servidor respondió con un error ({(int)respuesta.StatusCode}).";
    }
}
