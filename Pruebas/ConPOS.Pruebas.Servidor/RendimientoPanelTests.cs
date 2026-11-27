using System.Diagnostics;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ConPOS.Pruebas.Servidor;

/// <summary>
/// Búsqueda de productos del panel con un catálogo grande (50,000 productos con precio). Requisito: menos de 300 ms por
/// búsqueda (la del POS, en la caja, tiene su propia prueba de 200 ms).
/// </summary>
public sealed class RendimientoPanelTests(ServidorPruebas servidor, ITestOutputHelper salida) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public const int Productos = 50_000;
    private static readonly TimeSpan Maximo = TimeSpan.FromMilliseconds(300);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        if (await db.Productos.CountAsync() >= Productos)
        {
            return;
        }

        var categoria = (await db.Categorias.FirstAsync()).Id;
        var unidad = (await db.Unidades.FirstAsync(u => u.Codigo == "UND")).Id;
        var lista = (await db.ListasPrecio.FirstAsync(l => l.EsPredeterminada)).Id;

        // En bloque con SQL: crearlos uno a uno con EF tomaría minutos (cada uno pide su versión de sincronización).
        // Solo Guid y constantes de la prueba: no hay texto del usuario en el SQL.
#pragma warning disable EF1002
        await db.Database.ExecuteSqlRawAsync($$"""
            INSERT INTO productos (id, codigo, codigo_barras, nombre, categoria_id, unidad_base_id, tasa_itbis, stock_minimo, activo,
                                   creado_en, change_version, eliminado, es_kit)
            SELECT gen_random_uuid(), 'CARGA-' || lpad(i::text, 6, '0'), '746' || lpad(i::text, 10, '0'),
                   (ARRAY['Tornillo','Clavo','Tubo','Cable','Pintura','Martillo','Llave','Codo','Brocha','Cemento'])[1 + i % 10]
                       || ' de prueba ' || i || ' mm',
                   '{{categoria}}', '{{unidad}}', 18, 0, true, now(), nextval('sync_version'), false, false
            FROM generate_series(1, {{Productos}}) AS i;
            INSERT INTO producto_precios (id, producto_id, lista_precio_id, cantidad_minima, precio, creado_en, change_version, eliminado)
            SELECT gen_random_uuid(), p.id, '{{lista}}', 0, 100, now(), nextval('sync_version'), false
            FROM productos p WHERE p.codigo LIKE 'CARGA-%';
            ANALYZE productos; ANALYZE producto_precios;
            """);
#pragma warning restore EF1002
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(null)]                    // la lista sin filtro, primera página
    [InlineData("pintura de prueba 4")]   // por nombre (parte del texto)
    [InlineData("CARGA-031415")]          // por código
    [InlineData("7460000031415")]         // por código de barras (lo que manda el lector)
    [InlineData("no-existe-en-ninguno")]  // sin resultados: recorre todo
    public async Task La_busqueda_del_panel_responde_rapido_con_50000_productos(string? texto)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var productos = alcance.ServiceProvider.GetRequiredService<IProductoService>();
        await productos.BuscarAsync(new FiltroProductosDto(texto), CancellationToken.None);   // calentamiento

        var mejor = TimeSpan.MaxValue;
        PaginaDto<ProductoResumenDto>? pagina = null;
        for (var i = 0; i < 3; i++)
        {
            var reloj = Stopwatch.StartNew();
            pagina = await productos.BuscarAsync(new FiltroProductosDto(texto), CancellationToken.None);
            mejor = reloj.Elapsed < mejor ? reloj.Elapsed : mejor;
        }

        salida.WriteLine($"\"{texto}\": {mejor.TotalMilliseconds:N0} ms, {pagina!.Total:N0} resultados");
        Assert.True(mejor < Maximo, $"\"{texto}\": {mejor.TotalMilliseconds:N0} ms (máximo {Maximo.TotalMilliseconds} ms)");
        if (texto is "CARGA-031415" or "7460000031415")
        {
            Assert.Equal("CARGA-031415", Assert.Single(pagina.Elementos).Codigo);
            Assert.Equal(100m, pagina.Elementos[0].PrecioDetalle);
        }
    }
}
