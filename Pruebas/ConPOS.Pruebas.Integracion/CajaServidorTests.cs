using ConPOS.Caja.Infraestructura.Servicios;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConPOS.Pruebas.Integracion;

/// <summary>La caja real (cliente HTTP) conversando con el servidor real (en memoria).</summary>
public sealed class CajaServidorTests(WebApplicationFactory<Program> fabrica) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task La_caja_obtiene_el_estado_del_servidor()
    {
        var cliente = new ClienteServidorHttp(fabrica.CreateClient(), NullLogger<ClienteServidorHttp>.Instance);

        var estado = await cliente.ObtenerEstadoAsync(CancellationToken.None);

        Assert.NotNull(estado);
        Assert.Equal("0.1.0", estado.Version);
    }

    [Fact]
    public async Task Si_el_servidor_no_existe_la_caja_lo_reporta_sin_fallar()
    {
        using var http = new HttpClient
        {
            BaseAddress = new Uri("http://127.0.0.1:1"),
            Timeout = TimeSpan.FromSeconds(3),
        };
        var cliente = new ClienteServidorHttp(http, NullLogger<ClienteServidorHttp>.Instance);

        var estado = await cliente.ObtenerEstadoAsync(CancellationToken.None);

        Assert.Null(estado);
    }
}
