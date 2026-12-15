using System.Security.Claims;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Extensiones;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>
/// En el panel (Blazor Server) cada llamada a un servicio corre en su propio alcance. Antes todo el circuito compartía
/// el DbContext: dos consultas a la vez chocaban (la tabla se quedaba en "Buscando...") y se leían datos viejos.
/// </summary>
public sealed class PanelConsultasSimultaneasTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public async Task InitializeAsync() => await servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>Un alcance como el de una pestaña del panel abierta, con el administrador conectado.</summary>
    private AsyncServiceScope AbrirCircuito()
    {
        var alcance = servidor.Services.CreateAsyncScope();
        alcance.ServiceProvider.GetRequiredService<MarcaCircuito>().EsCircuito = true;
        var usuario = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, ServidorPruebas.AdminUsuario)], "Prueba"));
        ((IHostEnvironmentAuthenticationStateProvider)alcance.ServiceProvider.GetRequiredService<AuthenticationStateProvider>())
            .SetAuthenticationState(Task.FromResult(new AuthenticationState(usuario)));
        return alcance;
    }

    [Fact]
    public async Task Dos_consultas_a_la_vez_en_una_pestana_del_panel_no_chocan()
    {
        await using var circuito = AbrirCircuito();
        var catalogo = circuito.ServiceProvider.GetRequiredService<ICatalogoService>();
        var productos = circuito.ServiceProvider.GetRequiredService<IProductoService>();
        var inventario = circuito.ServiceProvider.GetRequiredService<IInventarioService>();

        for (var i = 0; i < 5; i++)
        {
            await Task.WhenAll(
                catalogo.ListarCategoriasAsync(false, CancellationToken.None),
                productos.BuscarAsync(new FiltroProductosDto(null, null, false, 1, 25), CancellationToken.None),
                inventario.ListarAlmacenesAsync(CancellationToken.None),
                inventario.BuscarExistenciasAsync(new FiltroExistenciasDto(null, null, false, false, 1, 25), CancellationToken.None));
        }
    }

    [Fact]
    public async Task La_operacion_conoce_al_usuario_del_panel()
    {
        await using var circuito = AbrirCircuito();

        var cuenta = await circuito.ServiceProvider.GetRequiredService<IMiCuentaService>().ObtenerAsync(CancellationToken.None);

        Assert.Equal(ServidorPruebas.AdminUsuario, cuenta.NombreUsuario);
    }

    [Fact]
    public async Task El_error_del_servicio_llega_con_su_tipo_original()
    {
        await using var circuito = AbrirCircuito();
        var secuencias = circuito.ServiceProvider.GetRequiredService<ISecuenciaService>();

        var error = await Assert.ThrowsAsync<DominioException>(() => secuencias.EliminarRangoAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Equal("El rango no existe.", error.Message);
    }

    [Fact]
    public async Task Fuera_del_panel_la_llamada_usa_el_alcance_actual()
    {
        await using var alcance = servidor.Services.CreateAsyncScope();

        var paginas = await alcance.ServiceProvider.GetRequiredService<IProductoService>()
            .BuscarAsync(new FiltroProductosDto(null, null, false, 1, 25), CancellationToken.None);

        Assert.NotNull(paginas);
        Assert.False(alcance.ServiceProvider.GetRequiredService<MarcaCircuito>().EsCircuito);
    }
}
