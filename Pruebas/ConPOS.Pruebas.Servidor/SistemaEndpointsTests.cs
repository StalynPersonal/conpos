using System.Net;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sistema;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ConPOS.Pruebas.Servidor;

public sealed class SistemaEndpointsTests(WebApplicationFactory<Program> fabrica) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task El_estado_devuelve_version_minima_de_caja_y_hora()
    {
        var cliente = fabrica.CreateClient();

        var estado = await cliente.GetFromJsonAsync<EstadoServidorResponse>(RutasApi.EstadoSistema);

        Assert.NotNull(estado);
        Assert.Equal("0.1.0", estado.Version);
        Assert.Equal("0.1.0", estado.VersionMinimaCaja);
        Assert.Equal("Desarrollo", estado.Ambiente);
        Assert.True((DateTimeOffset.UtcNow - estado.HoraServidor).Duration() < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task La_raiz_redirige_al_panel_de_administracion()
    {
        var cliente = fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var respuesta = await cliente.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/admin", respuesta.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task El_panel_de_administracion_responde()
    {
        var cliente = fabrica.CreateClient();

        var html = await cliente.GetStringAsync("/admin");

        Assert.Contains("ConPOS", html);
        Assert.Contains("Dashboard", html);
    }

    [Fact]
    public async Task Una_ruta_de_api_inexistente_devuelve_404()
    {
        var cliente = fabrica.CreateClient();

        var respuesta = await cliente.GetAsync("/api/no-existe");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}
