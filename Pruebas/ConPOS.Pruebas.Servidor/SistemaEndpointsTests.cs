using System.Net;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ConPOS.Pruebas.Servidor;

public sealed class SistemaEndpointsTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>
{
    [Fact]
    public async Task El_estado_devuelve_version_minima_de_caja_y_hora()
    {
        var cliente = servidor.CreateClient();

        var estado = await cliente.GetFromJsonAsync<EstadoServidorResponse>(RutasApi.EstadoSistema);

        Assert.NotNull(estado);
        Assert.Equal(typeof(Program).Assembly.GetName().Version!.ToString(3), estado.Version); // la de Directory.Build.props
        Assert.Equal("0.1.0", estado.VersionMinimaCaja);
        Assert.Equal("Desarrollo", estado.Ambiente);
        Assert.True((DateTimeOffset.UtcNow - estado.HoraServidor).Duration() < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task La_raiz_redirige_al_panel_de_administracion()
    {
        var cliente = servidor.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var respuesta = await cliente.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, respuesta.StatusCode);
        Assert.Equal("/admin", respuesta.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Una_ruta_de_api_inexistente_devuelve_404()
    {
        var cliente = servidor.CreateClient();

        var respuesta = await cliente.GetAsync("/api/no-existe");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}
