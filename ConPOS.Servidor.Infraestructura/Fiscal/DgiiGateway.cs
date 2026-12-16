using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Fiscal.Dgii;
using ConPOS.Comun.Fiscal.Firma;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.Logging;

namespace ConPOS.Servidor.Infraestructura.Fiscal;

/// <summary>
/// Cliente de los servicios web de la DGII (ADR 0011).
/// - Autenticación: GET semilla → se firma con el certificado del servidor → POST validarsemilla → token
///   (se guarda en memoria hasta poco antes de vencer y se renueva si la DGII responde 401).
/// - Envío: el XML como archivo "xml" (multipart/form-data) con el token Bearer.
/// Cualquier problema de red, de autenticación o de certificado se informa como "sin comunicación" para
/// reintentar; las respuestas de la DGII se traducen a <see cref="EstadoFiscal"/>.
/// </summary>
public sealed class DgiiGateway(HttpClient http, IProveedorCertificados certificados, TimeProvider reloj, ILogger<DgiiGateway> logger) : IFiscalGateway
{
    private static readonly ConcurrentDictionary<string, (string Token, DateTimeOffset Expira)> Tokens = new();

    public Task<RespuestaDgii> EnviarEcfAsync(AmbienteDgii ambiente, string huella, string rncEmisor, string encf, string xml, CancellationToken ct) =>
        EjecutarAsync(ambiente, huella, async token =>
        {
            using var respuesta = await EnviarArchivoAsync(UrlsDgii.RecepcionEcf(ambiente), token, xml, $"{rncEmisor}{encf}.xml", ct);
            var cuerpo = await LeerAsync(respuesta, ct);
            if (respuesta.IsSuccessStatusCode && Texto(cuerpo, "trackId") is { Length: > 0 } trackId)
            {
                return new RespuestaDgii(true, null, trackId, Mensajes(cuerpo));
            }

            return Fallo(respuesta, cuerpo);
        }, ct);

    public Task<RespuestaDgii> EnviarResumenAsync(AmbienteDgii ambiente, string huella, string rncEmisor, string encf, string xmlResumen, CancellationToken ct) =>
        EjecutarAsync(ambiente, huella, async token =>
        {
            using var respuesta = await EnviarArchivoAsync(UrlsDgii.RecepcionResumen(ambiente), token, xmlResumen, $"{rncEmisor}{encf}.xml", ct);
            var cuerpo = await LeerAsync(respuesta, ct);
            return respuesta.IsSuccessStatusCode && Estado(cuerpo) is { } estado
                ? new RespuestaDgii(true, estado, null, Mensajes(cuerpo))
                : Fallo(respuesta, cuerpo);
        }, ct);

    public Task<RespuestaDgii> ConsultarAsync(AmbienteDgii ambiente, string huella, string trackId, CancellationToken ct) =>
        EjecutarAsync(ambiente, huella, async token =>
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Get, UrlsDgii.ConsultaEstado(ambiente, trackId));
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var respuesta = await http.SendAsync(solicitud, ct);
            var cuerpo = await LeerAsync(respuesta, ct);
            return respuesta.IsSuccessStatusCode
                ? new RespuestaDgii(true, Estado(cuerpo) ?? EstadoFiscal.EnProceso, null, Mensajes(cuerpo))
                : Fallo(respuesta, cuerpo);
        }, ct);

    public Task<RespuestaDgii> AnularAsync(AmbienteDgii ambiente, string huella, string rncEmisor, string xmlAnecf, CancellationToken ct) =>
        EjecutarAsync(ambiente, huella, async token =>
        {
            using var respuesta = await EnviarArchivoAsync(UrlsDgii.AnulacionRangos(ambiente), token, xmlAnecf, $"{rncEmisor}ANECF.xml", ct);
            var cuerpo = await LeerAsync(respuesta, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                return Fallo(respuesta, cuerpo);
            }

            // La DGII responde {rnc, codigo, nombre, mensajes[]} sin tabla de códigos: se clasifica por el texto.
            var resultado = RespuestaAnulacion.Clasificar(Texto(cuerpo, "codigo"), [Texto(cuerpo, "nombre"), Mensajes(cuerpo)]);
            var estado = resultado switch
            {
                EstadoAnulacion.Aceptada => EstadoFiscal.Aceptado,
                EstadoAnulacion.Parcial => EstadoFiscal.AceptadoCondicional,
                _ => EstadoFiscal.Rechazado,
            };
            var mensajes = string.Join(" | ", new[] { Texto(cuerpo, "nombre"), Mensajes(cuerpo) }.Where(m => !string.IsNullOrWhiteSpace(m)));
            return new RespuestaDgii(true, estado, null, mensajes.Length == 0 ? null : mensajes);
        }, ct);

    /// <summary>Traduce el código de la DGII: 1 aceptado, 2 rechazado, 3 en proceso, 4 aceptado condicional (0 = aún no encontrado).</summary>
    internal static EstadoFiscal? Estado(JsonElement? cuerpo)
    {
        var codigo = Texto(cuerpo, "codigo");
        var estado = Texto(cuerpo, "estado")?.ToLowerInvariant();
        return codigo switch
        {
            "1" => EstadoFiscal.Aceptado,
            "2" => EstadoFiscal.Rechazado,
            "3" or "0" => EstadoFiscal.EnProceso,
            "4" => EstadoFiscal.AceptadoCondicional,
            _ => estado switch
            {
                null => null,
                var e when e.Contains("condicional") => EstadoFiscal.AceptadoCondicional,
                var e when e.Contains("rechazado") => EstadoFiscal.Rechazado,
                var e when e.Contains("aceptado") => EstadoFiscal.Aceptado,
                var e when e.Contains("proceso") || e.Contains("no encontrado") => EstadoFiscal.EnProceso,
                _ => null,
            },
        };
    }

    private async Task<RespuestaDgii> EjecutarAsync(AmbienteDgii ambiente, string huella, Func<string, Task<RespuestaDgii>> llamada, CancellationToken ct)
    {
        try
        {
            var respuesta = await llamada(await TokenAsync(ambiente, huella, ct));
            if (respuesta.HuboComunicacion || respuesta.Mensajes != NoAutorizado)
            {
                return respuesta;
            }

            // El token venció antes de tiempo: se pide otro y se reintenta una vez.
            Tokens.TryRemove(Clave(ambiente, huella), out _);
            return await llamada(await TokenAsync(ambiente, huella, ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ErrorDgii or JsonException
                                       or System.Security.Cryptography.CryptographicException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Sin comunicación con la DGII ({Ambiente})", ambiente);
            return RespuestaDgii.SinComunicacion(ex is TaskCanceledException ? "La DGII no respondió a tiempo." : ex.Message);
        }
    }

    private async Task<string> TokenAsync(AmbienteDgii ambiente, string huella, CancellationToken ct)
    {
        var clave = Clave(ambiente, huella);
        if (Tokens.TryGetValue(clave, out var guardado) && guardado.Expira > reloj.GetUtcNow().AddMinutes(2))
        {
            return guardado.Token;
        }

        using var certificado = certificados.Buscar(huella)
            ?? throw new ErrorDgii("No se encontró el certificado del servidor en el almacén de Windows. Revise Configuración fiscal.");

        var semilla = await http.GetStringAsync(UrlsDgii.Semilla(ambiente), ct);
        var (firmada, _) = FirmadorXml.Firmar(semilla, certificado);

        using var contenido = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(Encoding.UTF8.GetBytes(firmada));
        archivo.Headers.ContentType = new MediaTypeHeaderValue("text/xml");
        contenido.Add(archivo, "xml", "semilla.xml");
        using var respuesta = await http.PostAsync(UrlsDgii.ValidarSemilla(ambiente), contenido, ct);
        var cuerpo = await LeerAsync(respuesta, ct);
        if (!respuesta.IsSuccessStatusCode || Texto(cuerpo, "token") is not { Length: > 0 } token)
        {
            throw new ErrorDgii($"La DGII no aceptó la autenticación del certificado ({(int)respuesta.StatusCode}): {Mensajes(cuerpo) ?? "sin detalle"}");
        }

        var expira = DateTimeOffset.TryParse(Texto(cuerpo, "expira"), out var fecha) ? fecha : reloj.GetUtcNow().AddMinutes(50);
        Tokens[clave] = (token, expira);
        return token;
    }

    private async Task<HttpResponseMessage> EnviarArchivoAsync(string url, string token, string xml, string nombre, CancellationToken ct)
    {
        using var contenido = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(Encoding.UTF8.GetBytes(xml));
        archivo.Headers.ContentType = new MediaTypeHeaderValue("text/xml");
        contenido.Add(archivo, "xml", nombre);
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido };
        solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(solicitud, ct);
    }

    private const string NoAutorizado = "La DGII rechazó el token (401).";

    private static RespuestaDgii Fallo(HttpResponseMessage respuesta, JsonElement? cuerpo)
    {
        if (respuesta.StatusCode == HttpStatusCode.Unauthorized)
        {
            return RespuestaDgii.SinComunicacion(NoAutorizado);
        }

        var codigo = (int)respuesta.StatusCode;
        var detalle = Mensajes(cuerpo) ?? $"La DGII respondió {codigo}.";

        // "Correcto" pero sin trackId ni estado: respuesta incompleta (mantenimiento, proxy…). Solo es rechazo si
        // la DGII lo dice; si no, se reintenta en vez de quemar el comprobante como rechazado.
        if (respuesta.IsSuccessStatusCode)
        {
            return Estado(cuerpo) == EstadoFiscal.Rechazado
                ? new RespuestaDgii(true, EstadoFiscal.Rechazado, null, detalle)
                : RespuestaDgii.SinComunicacion($"La DGII respondió sin número de seguimiento: {detalle}");
        }

        // 5xx, 408 y 429: problema del servicio, se reintenta. El resto (400, 404…) es una respuesta de la DGII.
        return codigo >= 500 || respuesta.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
            ? RespuestaDgii.SinComunicacion(detalle)
            : new RespuestaDgii(true, EstadoFiscal.Rechazado, null, detalle);
    }

    private static async Task<JsonElement?> LeerAsync(HttpResponseMessage respuesta, CancellationToken ct)
    {
        var texto = await respuesta.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(texto).RootElement.Clone();
        }
        catch (JsonException)
        {
            return JsonDocument.Parse(JsonSerializer.Serialize(new { mensaje = texto.Length > 500 ? texto[..500] : texto })).RootElement.Clone();
        }
    }

    /// <summary>Propiedad de primer nivel sin distinguir mayúsculas (la DGII usa camelCase).</summary>
    internal static string? Texto(JsonElement? cuerpo, string nombre)
    {
        if (cuerpo is not { ValueKind: JsonValueKind.Object } objeto)
        {
            return null;
        }

        foreach (var propiedad in objeto.EnumerateObject())
        {
            if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
            {
                return propiedad.Value.ValueKind switch
                {
                    JsonValueKind.String => propiedad.Value.GetString(),
                    JsonValueKind.Number => propiedad.Value.GetRawText(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => null,
                };
            }
        }

        return null;
    }

    /// <summary>Mensajes de la DGII: el arreglo "mensajes" ({codigo, valor}) o el campo "mensaje"/"error".</summary>
    internal static string? Mensajes(JsonElement? cuerpo)
    {
        if (cuerpo is not { ValueKind: JsonValueKind.Object } objeto)
        {
            return null;
        }

        var partes = new List<string>();
        foreach (var propiedad in objeto.EnumerateObject())
        {
            if (propiedad.Name.Equals("mensajes", StringComparison.OrdinalIgnoreCase) && propiedad.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in propiedad.Value.EnumerateArray())
                {
                    var valor = m.ValueKind == JsonValueKind.String ? m.GetString() : Texto(m, "valor");
                    var codigo = Texto(m, "codigo");
                    if (!string.IsNullOrWhiteSpace(valor))
                    {
                        partes.Add(string.IsNullOrEmpty(codigo) || codigo == "0" ? valor : $"{codigo}: {valor}");
                    }
                }
            }
        }

        foreach (var campo in new[] { "mensaje", "error" })
        {
            if (Texto(cuerpo, campo) is { Length: > 0 } texto && texto != "false")
            {
                partes.Add(texto);
            }
        }

        return partes.Count == 0 ? null : string.Join(" | ", partes);
    }

    private static string Clave(AmbienteDgii ambiente, string huella) => $"{ambiente}:{huella}";

    private sealed class ErrorDgii(string mensaje) : Exception(mensaje);
}
