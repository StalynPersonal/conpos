using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Aplicacion.Servicios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>
/// Fase 13: el servidor procesa cada lote de la caja con un mismo contexto y una transacción por operación. Entre una y otra
/// pueden entrar las operaciones de otra caja; ninguna lectura puede quedar desactualizada.
/// </summary>
public sealed class ConcurrenciaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public async Task InitializeAsync() => await servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Una_existencia_en_memoria_de_una_transaccion_anterior_se_relee_y_no_pisa_lo_que_movio_otra_caja()
    {
        var almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.EsPrincipal).Id;
        var und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None))).Single(u => u.Codigo == "UND").Id;
        var lista = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None))).Single(l => l.EsPredeterminada).Id;
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First().Id;
        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            "CONC-1", null, "Producto concurrente", null, categoria, null, und, TasaItbis.General, 0, [], [new PrecioDto(lista, 0, 100m, null)]), CancellationToken.None));

        MovimientoInventario Venta(decimal cantidad) =>
            new(Guid.CreateVersion7(), producto, almacen, TipoMovimiento.Venta, cantidad, null, "Venta", null, DateTimeOffset.UtcNow, "cajero", null);

        // "Caja A": un solo contexto, como el lote de una sincronización.
        await using var loteA = servidor.Services.CreateAsyncScope();
        var motorA = loteA.ServiceProvider.GetRequiredService<MotorInventario>();
        var transaccionA = loteA.ServiceProvider.GetRequiredService<ITransaccion>();
        await transaccionA.EjecutarAsync(async ct => await motorA.AplicarAsync(new MovimientoInventario(Guid.CreateVersion7(), producto, almacen,
            TipoMovimiento.Compra, 10, 50m, "Compra", null, DateTimeOffset.UtcNow, "admin", null), ct), CancellationToken.None);
        await transaccionA.EjecutarAsync(ct => motorA.AplicarAsync(Venta(1), ct), CancellationToken.None);   // 10 → 9

        // "Caja B" vende 3 en medio, con su propio contexto.
        await using (var loteB = servidor.Services.CreateAsyncScope())
        {
            var motorB = loteB.ServiceProvider.GetRequiredService<MotorInventario>();
            await loteB.ServiceProvider.GetRequiredService<ITransaccion>().EjecutarAsync(ct => motorB.AplicarAsync(Venta(3), ct), CancellationToken.None); // 9 → 6
        }

        // La siguiente operación del lote de A no puede partir de su 9 en memoria.
        var final = await transaccionA.EjecutarAsync(ct => motorA.AplicarAsync(Venta(2), ct), CancellationToken.None);
        Assert.Equal(4m, final!.Cantidad);

        await using var lectura = servidor.Services.CreateAsyncScope();
        var db = lectura.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        Assert.Equal(4m, await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == almacen).Select(e => e.Cantidad).SingleAsync());
    }
}
