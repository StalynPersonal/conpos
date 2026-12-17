using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Caja.Infraestructura.Configuracion;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ConPOS.Caja.Infraestructura.Servicios;

/// <remarks>
/// El tiempo de espera va por llamada (el HttpClient no tiene límite propio): las consultas normales esperan
/// <see cref="OpcionesCaja.TiempoEsperaSegundos"/>; la subida del respaldo, hasta <see cref="EsperaRespaldo"/>.
/// </remarks>
public sealed class ClienteServidorHttp(HttpClient http, IUbicacionServidor ubicacion, ILogger<ClienteServidorHttp> logger, IOptions<OpcionesCaja>? opciones = null)
    : IClienteServidor
{
    private const string SinConexion = "No se pudo conectar con el servidor. Revise la dirección y que el servidor esté encendido.";
    public static readonly TimeSpan EsperaRespaldo = TimeSpan.FromMinutes(10);
    private readonly TimeSpan _espera = TimeSpan.FromSeconds(opciones?.Value.TiempoEsperaSegundos ?? 30);

    private CancellationTokenSource Limite(CancellationToken cancellationToken, TimeSpan? espera = null)
    {
        var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(espera ?? _espera);
        return limite;
    }

    public async Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken)
    {
        if (ubicacion.Url is not { } servidor)
        {
            return null;
        }

        try
        {
            using var limite = Limite(cancellationToken);
            return await http.GetFromJsonAsync<EstadoServidorResponse>(new Uri(servidor, RutasApi.EstadoSistema), limite.Token);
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

    public Task<ResultadoServidor<EnviarOperacionesResponse>> EnviarOperacionesAsync(
        string token, EnviarOperacionesRequest solicitud, CancellationToken cancellationToken) =>
        ConTokenAsync<EnviarOperacionesResponse>(HttpMethod.Post, RutasApi.EnviarOperaciones, token, solicitud, cancellationToken);

    public Task<ResultadoServidor<CambiosResponse<T>>> ObtenerCambiosAsync<T>(
        string token, string entidad, long desde, int limite, CancellationToken cancellationToken) =>
        ConTokenAsync<CambiosResponse<T>>(HttpMethod.Get, $"{RutasApi.Cambios}/{entidad}?desde={desde}&limite={limite}", token, null, cancellationToken);

    public Task<ResultadoServidor<string>> EnviarLatidoAsync(string token, LatidoRequest latido, CancellationToken cancellationToken) =>
        ConTokenAsync<string>(HttpMethod.Post, RutasApi.Latido, token, latido, cancellationToken, sinCuerpo: true);

    public Task<ResultadoServidor<ConfiguracionTerminalResponse>> ObtenerConfiguracionAsync(string token, CancellationToken cancellationToken) =>
        ConTokenAsync<ConfiguracionTerminalResponse>(HttpMethod.Get, RutasApi.ConfiguracionTerminal, token, null, cancellationToken);

    public Task<ResultadoServidor<SecuenciasCajaResponse>> ObtenerSecuenciasAsync(string token, CancellationToken cancellationToken) =>
        ConTokenAsync<SecuenciasCajaResponse>(HttpMethod.Get, RutasApi.Secuencias, token, null, cancellationToken);

    public Task<ResultadoServidor<SolicitarSecuenciaResponse>> SolicitarSecuenciaAsync(
        string token, SolicitarSecuenciaRequest solicitud, CancellationToken cancellationToken) =>
        ConTokenAsync<SolicitarSecuenciaResponse>(HttpMethod.Post, RutasApi.SolicitarSecuencia, token, solicitud, cancellationToken);

    public Task<ResultadoServidor<EnviarComprobantesResponse>> EnviarComprobantesAsync(
        string token, EnviarComprobantesRequest solicitud, CancellationToken cancellationToken) =>
        ConTokenAsync<EnviarComprobantesResponse>(HttpMethod.Post, RutasApi.EnviarComprobantes, token, solicitud, cancellationToken);

    public Task<ResultadoServidor<EstadosFiscalesResponse>> ConsultarEstadosFiscalesAsync(
        string token, EstadosFiscalesRequest solicitud, CancellationToken cancellationToken) =>
        ConTokenAsync<EstadosFiscalesResponse>(HttpMethod.Post, RutasApi.EstadosFiscales, token, solicitud, cancellationToken);

    public Task<ResultadoServidor<CotizacionConsultaResponse>> ObtenerCotizacionAsync(string token, string numero, CancellationToken cancellationToken) =>
        ConTokenAsync<CotizacionConsultaResponse>(HttpMethod.Get, $"{RutasApi.CotizacionPorNumero}/{Uri.EscapeDataString(numero)}", token, null, cancellationToken);

    public Task<ResultadoServidor<VentaDevolucionResponse>> ObtenerVentaParaDevolucionAsync(string token, string encf, CancellationToken cancellationToken) =>
        ConTokenAsync<VentaDevolucionResponse>(HttpMethod.Get, $"{RutasApi.VentaPorENcf}/{Uri.EscapeDataString(encf)}", token, null, cancellationToken);

    public Task<ResultadoServidor<NotaCreditoConsultaResponse>> ObtenerNotaCreditoAsync(string token, string encf, CancellationToken cancellationToken) =>
        ConTokenAsync<NotaCreditoConsultaResponse>(HttpMethod.Get, $"{RutasApi.NotaCreditoPorENcf}/{Uri.EscapeDataString(encf)}", token, null, cancellationToken);

    public Task<ResultadoServidor<DevolucionConsultaResponse>> ObtenerDevolucionAsync(string token, string texto, CancellationToken cancellationToken) =>
        ConTokenAsync<DevolucionConsultaResponse>(HttpMethod.Get, $"{RutasApi.DevolucionPorNumero}/{Uri.EscapeDataString(texto)}", token, null, cancellationToken);

    public Task<ResultadoServidor<AbonoConsultaResponse>> ObtenerAbonoAsync(string token, string numero, CancellationToken cancellationToken) =>
        ConTokenAsync<AbonoConsultaResponse>(HttpMethod.Get, $"{RutasApi.AbonoPorNumero}/{Uri.EscapeDataString(numero)}", token, null, cancellationToken);

    public Task<ResultadoServidor<string>> EnviarCorreoAsync(string token, EnviarCorreoRequest solicitud, CancellationToken cancellationToken) =>
        ConTokenAsync<string>(HttpMethod.Post, RutasApi.CorreoDocumento, token, solicitud, cancellationToken, sinCuerpo: true, espera: TimeSpan.FromSeconds(90));

    public Task<ResultadoServidor<string>> EnviarRespaldoAsync(string token, string nombre, Stream contenido, CancellationToken cancellationToken) =>
        ConTokenAsync<string>(HttpMethod.Post, $"{RutasApi.RespaldoTerminal}?nombre={Uri.EscapeDataString(nombre)}", token,
            new StreamContent(contenido), cancellationToken, sinCuerpo: true, espera: EsperaRespaldo);

    /// <summary>Llamada autenticada con el token de la caja. Un 401 se informa aparte para renovar el token.</summary>
    private async Task<ResultadoServidor<T>> ConTokenAsync<T>(
        HttpMethod metodo, string ruta, string token, object? cuerpo, CancellationToken cancellationToken, bool sinCuerpo = false, TimeSpan? espera = null)
        where T : class
    {
        if (ubicacion.Url is not { } servidor)
        {
            return new ResultadoServidor<T>(null, "La caja no tiene servidor configurado.");
        }

        var destino = new Uri(servidor, ruta);
        try
        {
            using var solicitud = new HttpRequestMessage(metodo, destino);
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (cuerpo is not null)
            {
                solicitud.Content = cuerpo as HttpContent ?? JsonContent.Create(cuerpo);
            }

            using var limite = Limite(cancellationToken, espera);
            using var respuesta = await http.SendAsync(solicitud, limite.Token);
            if (respuesta.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new ResultadoServidor<T>(null, "El servidor no aceptó la credencial de la caja.", NoAutorizado: true);
            }

            if (respuesta.StatusCode == HttpStatusCode.NotFound)
            {
                return new ResultadoServidor<T>(null, "No se encontró en el servidor.", NoEncontrado: true);
            }

            if (!respuesta.IsSuccessStatusCode)
            {
                return new ResultadoServidor<T>(null, await LeerErrorAsync(respuesta, cancellationToken));
            }

            if (sinCuerpo)
            {
                return new ResultadoServidor<T>((T)(object)"ok", null);
            }

            return new ResultadoServidor<T>(await respuesta.Content.ReadFromJsonAsync<T>(cancellationToken), null);
        }
        catch (HttpRequestException ex)
        {
            logger.LogDebug(ex, "Servidor no disponible en {Destino}", destino);
            return new ResultadoServidor<T>(null, SinConexion);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ResultadoServidor<T>(null, SinConexion);
        }
    }

    private async Task<ResultadoServidor<T>> EnviarAsync<T>(Uri destino, object cuerpo, CancellationToken cancellationToken) where T : class
    {
        try
        {
            using var limite = Limite(cancellationToken);
            using var respuesta = await http.PostAsJsonAsync(destino, cuerpo, limite.Token);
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
