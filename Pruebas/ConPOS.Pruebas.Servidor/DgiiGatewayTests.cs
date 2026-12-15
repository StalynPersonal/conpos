using System.Net;
using System.Text;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Fiscal.Firma;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Infraestructura.Fiscal;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Cliente de la DGII contra respuestas HTTP simuladas (nunca contra la DGII real).</summary>
public sealed class DgiiGatewayTests
{
    // Misma forma que devuelve la DGII (declaración XML, espacios de nombres y sangría).
    private const string Semilla = """
        <?xml version="1.0" encoding="utf-8"?>
        <SemillaModel xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
          <valor>q1w2e3</valor>
          <fecha>2026-11-20T10:00:00.1234567-04:00</fecha>
        </SemillaModel>
        """;

    private sealed class DgiiHttpFalsa : HttpMessageHandler
    {
        public List<(HttpMethod Metodo, string Url, string? Autorizacion, string Cuerpo)> Solicitudes { get; } = [];
        public Func<HttpRequestMessage, HttpResponseMessage?>? Responder { get; set; }
        public int TokensEmitidos { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage solicitud, CancellationToken ct)
        {
            var cuerpo = solicitud.Content is null ? string.Empty : await solicitud.Content.ReadAsStringAsync(ct);
            var url = solicitud.RequestUri!.ToString();
            Solicitudes.Add((solicitud.Method, url, solicitud.Headers.Authorization?.Parameter, cuerpo));

            if (url.EndsWith("/autenticacion/semilla"))
            {
                return Texto(HttpStatusCode.OK, Semilla, "text/xml");
            }

            if (url.EndsWith("/autenticacion/validarsemilla"))
            {
                TokensEmitidos++;
                return Texto(HttpStatusCode.OK, $$"""{"token":"tok-{{TokensEmitidos}}","expira":"{{DateTimeOffset.UtcNow.AddHours(1):O}}"}""");
            }

            return Responder?.Invoke(solicitud) ?? Texto(HttpStatusCode.NotFound, "{}");
        }

        public static HttpResponseMessage Texto(HttpStatusCode estado, string cuerpo, string tipo = "application/json") =>
            new(estado) { Content = new StringContent(cuerpo, Encoding.UTF8, tipo) };
    }

    private static (DgiiGateway Gateway, DgiiHttpFalsa Http, CertificadosPrueba Certificados) Crear()
    {
        var http = new DgiiHttpFalsa();
        var certificados = new CertificadosPrueba($"Servidor {Guid.NewGuid():N}");   // huella única: no comparte token con otras pruebas
        return (new DgiiGateway(new HttpClient(http), certificados, TimeProvider.System, NullLogger<DgiiGateway>.Instance), http, certificados);
    }

    [Fact]
    public async Task Se_autentica_con_la_semilla_firmada_y_envia_el_xml_con_el_token()
    {
        var (gateway, http, certificados) = Crear();
        http.Responder = s => s.RequestUri!.AbsolutePath.EndsWith("/recepcion/api/facturaselectronicas")
            ? DgiiHttpFalsa.Texto(HttpStatusCode.OK, """{"trackId":"abc-123","error":null,"mensaje":null}""")
            : null;

        var respuesta = await gateway.EnviarEcfAsync(AmbienteDgii.Certificacion, certificados.Huella, "101000001", "E310000000001", "<ECF/>", CancellationToken.None);

        Assert.Equal((true, "abc-123"), (respuesta.HuboComunicacion, respuesta.TrackId));
        var validar = Assert.Single(http.Solicitudes, s => s.Url.EndsWith("/validarsemilla"));
        Assert.StartsWith("https://ecf.dgii.gov.do/certecf/", validar.Url);
        Assert.Contains("<valor>q1w2e3</valor>", validar.Cuerpo);
        Assert.Contains("<SignatureValue>", validar.Cuerpo);   // la semilla va firmada
        var envio = Assert.Single(http.Solicitudes, s => s.Url.Contains("facturaselectronicas"));
        Assert.Equal("tok-1", envio.Autorizacion);
        Assert.Contains("filename=101000001E310000000001.xml", envio.Cuerpo);

        // El token se reutiliza mientras no venza.
        await gateway.EnviarEcfAsync(AmbienteDgii.Certificacion, certificados.Huella, "101000001", "E310000000002", "<ECF/>", CancellationToken.None);
        Assert.Equal(1, http.TokensEmitidos);
    }

    [Theory]
    [InlineData("""{"codigo":1,"estado":"Aceptado","mensajes":[]}""", EstadoFiscal.Aceptado)]
    [InlineData("""{"codigo":"2","estado":"Rechazado","mensajes":[{"codigo":"145","valor":"Monto total no cuadra"}]}""", EstadoFiscal.Rechazado)]
    [InlineData("""{"codigo":3,"estado":"En Proceso"}""", EstadoFiscal.EnProceso)]
    [InlineData("""{"codigo":4,"estado":"Aceptado Condicional"}""", EstadoFiscal.AceptadoCondicional)]
    [InlineData("""{"estado":"Rechazado"}""", EstadoFiscal.Rechazado)]
    public async Task Traduce_el_resultado_de_la_consulta(string json, EstadoFiscal esperado)
    {
        var (gateway, http, certificados) = Crear();
        http.Responder = s => s.RequestUri!.AbsolutePath.Contains("consultaresultado") ? DgiiHttpFalsa.Texto(HttpStatusCode.OK, json) : null;

        var respuesta = await gateway.ConsultarAsync(AmbienteDgii.Pruebas, certificados.Huella, "abc-123", CancellationToken.None);

        Assert.Equal(esperado, respuesta.Estado);
        if (esperado == EstadoFiscal.Rechazado && json.Contains("145"))
        {
            Assert.Equal("145: Monto total no cuadra", respuesta.Mensajes);
        }
    }

    [Fact]
    public async Task Un_error_del_servicio_se_reintenta_y_uno_de_validacion_es_rechazo()
    {
        var (gateway, http, certificados) = Crear();

        http.Responder = _ => DgiiHttpFalsa.Texto(HttpStatusCode.ServiceUnavailable, "");
        var caida = await gateway.EnviarEcfAsync(AmbienteDgii.Pruebas, certificados.Huella, "101000001", "E310000000001", "<ECF/>", CancellationToken.None);
        Assert.False(caida.HuboComunicacion);

        http.Responder = _ => DgiiHttpFalsa.Texto(HttpStatusCode.BadRequest, """{"trackId":null,"error":"El XML no cumple el formato","mensaje":null}""");
        var invalido = await gateway.EnviarEcfAsync(AmbienteDgii.Pruebas, certificados.Huella, "101000001", "E310000000001", "<ECF/>", CancellationToken.None);
        Assert.Equal((true, EstadoFiscal.Rechazado), (invalido.HuboComunicacion, invalido.Estado));
        Assert.Contains("no cumple el formato", invalido.Mensajes);

        // 200 sin trackId (p. ej. una página de mantenimiento): no es un rechazo, se reintenta.
        http.Responder = s => s.RequestUri!.AbsolutePath.Contains("facturaselectronicas")
            ? DgiiHttpFalsa.Texto(HttpStatusCode.OK, "<html>Servicio en mantenimiento</html>") : null;
        var incompleta = await gateway.EnviarEcfAsync(AmbienteDgii.Pruebas, certificados.Huella, "101000001", "E310000000001", "<ECF/>", CancellationToken.None);
        Assert.False(incompleta.HuboComunicacion);
        Assert.Null(incompleta.Estado);

        http.Responder = _ => throw new HttpRequestException("No se puede resolver el nombre del host");
        var sinRed = await gateway.ConsultarAsync(AmbienteDgii.Pruebas, certificados.Huella, "x", CancellationToken.None);
        Assert.False(sinRed.HuboComunicacion);
    }

    [Fact]
    public async Task Si_la_dgii_rechaza_el_token_pide_otro_y_reintenta_una_vez()
    {
        var (gateway, http, certificados) = Crear();
        var intentos = 0;
        http.Responder = s => s.RequestUri!.AbsolutePath.Contains("recepcionfc")
            ? ++intentos == 1
                ? DgiiHttpFalsa.Texto(HttpStatusCode.Unauthorized, "")
                : DgiiHttpFalsa.Texto(HttpStatusCode.OK, """{"codigo":1,"estado":"Aceptado","encf":"E320000000001"}""")
            : null;

        var respuesta = await gateway.EnviarResumenAsync(AmbienteDgii.Produccion, certificados.Huella, "101000001", "E320000000001", "<RFCE/>", CancellationToken.None);

        Assert.Equal(EstadoFiscal.Aceptado, respuesta.Estado);
        Assert.Equal(2, http.TokensEmitidos);
        Assert.Contains(http.Solicitudes, s => s.Url.StartsWith("https://fc.dgii.gov.do/ecf/recepcionfc/"));
    }

    [Fact]
    public async Task Sin_el_certificado_del_servidor_no_hay_comunicacion()
    {
        var (gateway, _, certificados) = Crear();
        certificados.Instalado = false;

        var respuesta = await gateway.ConsultarAsync(AmbienteDgii.Pruebas, certificados.Huella, "x", CancellationToken.None);

        Assert.False(respuesta.HuboComunicacion);
        Assert.Contains("certificado", respuesta.Mensajes);
    }
}
