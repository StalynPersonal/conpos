using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

public sealed class InventarioServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private Guid _almacenPrincipal;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        _almacenPrincipal = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None)))
            .Single(a => a.EsPrincipal).Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<Guid> CrearProductoAsync(string codigo, decimal stockMinimo = 0)
    {
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        return await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, TasaItbis.General, stockMinimo,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, 100m, null)]), CancellationToken.None));
    }

    private Task<ResultadoMovimientoDto> Mover(Guid producto, TipoMovimiento tipo, decimal cantidad, decimal? costo = null, Guid? id = null, Guid? almacen = null) =>
        servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(id ?? Guid.CreateVersion7(), producto, almacen ?? _almacenPrincipal, tipo, cantidad, costo, "Prueba", null, DateTimeOffset.UtcNow),
            CancellationToken.None));

    private async Task<decimal> ExistenciaAsync(Guid producto, Guid? almacen = null)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == (almacen ?? _almacenPrincipal))
            .Select(e => e.Cantidad).SingleOrDefaultAsync();
    }

    [Fact]
    public async Task Compras_y_ventas_actualizan_saldo_costo_y_kardex()
    {
        var producto = await CrearProductoAsync("INV-1");

        await Mover(producto, TipoMovimiento.Compra, 10, 100m);
        await Mover(producto, TipoMovimiento.Compra, 30, 120m);
        var venta = await Mover(producto, TipoMovimiento.Venta, 5);

        Assert.Equal(35m, venta.Saldo);
        Assert.Equal(115m, venta.CostoPromedio);

        var kardex = await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<MovimientoDto>>(s => s.KardexAsync(producto, null, CancellationToken.None));
        Assert.Equal([-5m, 30m, 10m], kardex.Select(m => m.CantidadConSigno));
        Assert.Equal([35m, 40m, 10m], kardex.Select(m => m.SaldoDespues));
        Assert.Equal(115m, kardex[0].CostoUnitario);
        Assert.Equal("admin", kardex[0].Usuario is null ? "admin" : kardex[0].Usuario);
    }

    [Fact]
    public async Task Reenviar_el_mismo_movimiento_no_lo_duplica()
    {
        var producto = await CrearProductoAsync("INV-IDEM");
        var id = Guid.CreateVersion7();

        var primero = await Mover(producto, TipoMovimiento.Compra, 10, 50m, id);
        var reenvio = await Mover(producto, TipoMovimiento.Compra, 10, 50m, id);

        Assert.True(primero.Aplicado);
        Assert.False(reenvio.Aplicado);
        Assert.Equal(10m, await ExistenciaAsync(producto));
    }

    [Fact]
    public async Task Veinte_ventas_simultaneas_no_pierden_ninguna_cantidad()
    {
        var producto = await CrearProductoAsync("INV-CONC");
        await Mover(producto, TipoMovimiento.Compra, 100, 10m);

        // Cada venta en su propio alcance (como 20 cajas sincronizando a la vez).
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Mover(producto, TipoMovimiento.Venta, 3))));

        Assert.Equal(40m, await ExistenciaAsync(producto));

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        Assert.Equal(21, await db.MovimientosInventario.CountAsync(m => m.ProductoId == producto));
        var saldos = await db.MovimientosInventario.Where(m => m.ProductoId == producto && m.Tipo == TipoMovimiento.Venta)
            .Select(m => m.SaldoDespues).ToListAsync();
        Assert.Equal(20, saldos.Distinct().Count()); // cada venta vio un saldo distinto: se aplicaron en serie
    }

    [Fact]
    public async Task Conteo_fisico_genera_ajustes_por_diferencia()
    {
        var producto = await CrearProductoAsync("INV-CONTEO");
        await Mover(producto, TipoMovimiento.Compra, 20, 10m);

        var conteoId = await servidor.EjecutarAsync<IConteoService, Guid>(s =>
            s.CrearAsync(new CrearConteoDto(_almacenPrincipal, "Conteo de prueba", null, [producto]), CancellationToken.None));
        await servidor.EjecutarAsync<IConteoService>(s => s.ContarAsync(conteoId, new Dictionary<Guid, decimal?> { [producto] = 17 }, CancellationToken.None));

        await Mover(producto, TipoMovimiento.Venta, 1); // venta entre el conteo y la aplicación: existencia 19
        await servidor.EjecutarAsync<IConteoService>(s => s.AplicarAsync(conteoId, "Merma", CancellationToken.None));

        Assert.Equal(17m, await ExistenciaAsync(producto));
        var conteo = await servidor.EjecutarAsync<IConteoService, ConteoDto?>(s => s.ObtenerAsync(conteoId, CancellationToken.None));
        Assert.Equal(EstadoConteo.Aplicado, conteo!.Estado);
        Assert.Equal(-2m, conteo.Lineas.Single().DiferenciaAplicada);
        Assert.Equal("INV-CONTEO", conteo.Lineas.Single().Codigo);
    }

    [Fact]
    public async Task Borrar_una_cantidad_ya_guardada_deja_el_producto_sin_contar()
    {
        var producto = await CrearProductoAsync("INV-BORRAR");
        await Mover(producto, TipoMovimiento.Compra, 20, 10m);

        var conteoId = await servidor.EjecutarAsync<IConteoService, Guid>(s =>
            s.CrearAsync(new CrearConteoDto(_almacenPrincipal, "Conteo con corrección", null, [producto]), CancellationToken.None));
        await servidor.EjecutarAsync<IConteoService>(s => s.ContarAsync(conteoId, new Dictionary<Guid, decimal?> { [producto] = 5 }, CancellationToken.None));
        await servidor.EjecutarAsync<IConteoService>(s => s.ContarAsync(conteoId, new Dictionary<Guid, decimal?> { [producto] = null }, CancellationToken.None));

        var conteo = await servidor.EjecutarAsync<IConteoService, ConteoDto?>(s => s.ObtenerAsync(conteoId, CancellationToken.None));
        Assert.Null(conteo!.Lineas.Single().CantidadContada);
        Assert.Equal(0, conteo.Contadas);
    }

    [Fact]
    public async Task El_panel_y_la_sincronizacion_tocando_el_mismo_producto_no_se_interbloquean()
    {
        var producto = await CrearProductoAsync("INV-CANDADO");
        await Mover(producto, TipoMovimiento.Compra, 10, 10m);
        var panelTieneLaFila = new TaskCompletionSource();
        var seguir = new TaskCompletionSource();

        // Panel: bloquea la existencia, espera, la modifica y guarda (el guardado toma el candado de versiones).
        var panel = Task.Run(async () =>
        {
            await using var alcance = servidor.Services.CreateAsyncScope();
            var sp = alcance.ServiceProvider;
            await sp.GetRequiredService<ITransaccion>().EjecutarAsync(async ct =>
            {
                var existencia = await sp.GetRequiredService<IInventarioRepository>().ObtenerParaActualizarAsync(producto, _almacenPrincipal, ct);
                panelTieneLaFila.SetResult();
                await seguir.Task;
                sp.GetRequiredService<ConPOSDbContext>().Entry(existencia).Property(e => e.Cantidad).CurrentValue = existencia.Cantidad + 1;
                return 0;
            }, CancellationToken.None);
        });

        // Sincronización: toma el candado de versiones y luego la misma existencia.
        await panelTieneLaFila.Task;
        var sincronizacion = Task.Run(async () =>
        {
            await using var alcance = servidor.Services.CreateAsyncScope();
            var sp = alcance.ServiceProvider;
            await sp.GetRequiredService<ITransaccion>().EjecutarAsync(async ct =>
            {
                await sp.GetRequiredService<ISincronizacionRepository>().BloquearAsync(ct);
                await sp.GetRequiredService<IInventarioRepository>().ObtenerParaActualizarAsync(producto, _almacenPrincipal, ct);
                return 0;
            }, CancellationToken.None);
        });

        await Task.Delay(300);   // la sincronización llega a esperar mientras el panel tiene la fila
        seguir.SetResult();

        // Antes: PostgreSQL detectaba el interbloqueo (40P01) y una de las dos fallaba.
        await Task.WhenAll(panel, sincronizacion).WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Renombrar_un_almacen_cambia_solo_el_nombre()
    {
        var sucursal = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<SucursalDto>>(s => s.ListarSucursalesAsync(CancellationToken.None))).First();
        var almacen = await servidor.EjecutarAsync<IInventarioService, AlmacenDto>(s => s.CrearAlmacenAsync(sucursal.Id, "Deposito", CancellationToken.None));

        var renombrado = await servidor.EjecutarAsync<IInventarioService, AlmacenDto>(s => s.ActualizarAlmacenAsync(almacen.Id, "Deposito Norte", CancellationToken.None));
        Assert.Equal("Deposito Norte", renombrado.Nombre);
        Assert.Equal(almacen.SucursalId, renombrado.SucursalId);
        Assert.False(renombrado.EsPrincipal);

        var listado = await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None));
        Assert.Contains(listado, a => a.Id == almacen.Id && a.Nombre == "Deposito Norte");
    }

    [Fact]
    public async Task Transferencia_sale_del_origen_y_entra_lo_recibido_al_destino()
    {
        var producto = await CrearProductoAsync("INV-TRANS");
        await Mover(producto, TipoMovimiento.Compra, 50, 20m);
        var sucursal = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<SucursalDto>>(s => s.ListarSucursalesAsync(CancellationToken.None))).First();
        var patio = await servidor.EjecutarAsync<IInventarioService, AlmacenDto>(s => s.CrearAlmacenAsync(sucursal.Id, "Patio", CancellationToken.None));

        var insuficiente = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<ITransferenciaService, Guid>(s =>
            s.CrearAsync(new CrearTransferenciaDto(_almacenPrincipal, patio.Id, [(producto, 60m)]), CancellationToken.None)));
        Assert.Contains("Existencia insuficiente", insuficiente.Message);

        var id = await servidor.EjecutarAsync<ITransferenciaService, Guid>(s =>
            s.CrearAsync(new CrearTransferenciaDto(_almacenPrincipal, patio.Id, [(producto, 10m)]), CancellationToken.None));
        Assert.Equal(40m, await ExistenciaAsync(producto));
        Assert.Equal(0m, await ExistenciaAsync(producto, patio.Id));

        await servidor.EjecutarAsync<ITransferenciaService>(s => s.RecibirAsync(id, new Dictionary<Guid, decimal> { [producto] = 9 }, CancellationToken.None));

        Assert.Equal(9m, await ExistenciaAsync(producto, patio.Id));
        var transferencia = await servidor.EjecutarAsync<ITransferenciaService, TransferenciaDto?>(s => s.ObtenerAsync(id, CancellationToken.None));
        Assert.Equal(EstadoTransferencia.Recibida, transferencia!.Estado);
        Assert.Equal(-1m, transferencia.Lineas.Single().Diferencia);
        Assert.Equal(20m, transferencia.Lineas.Single().CostoUnitario);
    }

    [Fact]
    public async Task Alertas_y_filtros_de_bajo_minimo_y_negativas()
    {
        var bajo = await CrearProductoAsync("INV-BAJO", stockMinimo: 10);
        var negativo = await CrearProductoAsync("INV-NEG");
        await Mover(bajo, TipoMovimiento.Compra, 5, 1m);
        await Mover(negativo, TipoMovimiento.Venta, 2);

        var alertas = await servidor.EjecutarAsync<IInventarioService, AlertasInventarioDto>(s => s.ObtenerAlertasAsync(CancellationToken.None));
        Assert.True(alertas.BajoMinimo >= 1);
        Assert.True(alertas.Negativas >= 1);

        var soloNegativas = await servidor.EjecutarAsync<IInventarioService, PaginaDto<ExistenciaDto>>(s =>
            s.BuscarExistenciasAsync(new FiltroExistenciasDto(SoloNegativas: true), CancellationToken.None));
        Assert.Contains(soloNegativas.Elementos, e => e.Codigo == "INV-NEG" && e.Negativa);
        Assert.DoesNotContain(soloNegativas.Elementos, e => e.Codigo == "INV-BAJO");

        var soloBajo = await servidor.EjecutarAsync<IInventarioService, PaginaDto<ExistenciaDto>>(s =>
            s.BuscarExistenciasAsync(new FiltroExistenciasDto(Texto: "inv-bajo", SoloBajoMinimo: true), CancellationToken.None));
        Assert.True(Assert.Single(soloBajo.Elementos).BajoMinimo);
    }

    [Fact]
    public async Task Los_movimientos_no_llenan_la_auditoria_pero_la_existencia_sube_de_version()
    {
        var producto = await CrearProductoAsync("INV-VERSION");
        await Mover(producto, TipoMovimiento.Compra, 5, 1m);

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        long Version() => db.Existencias.AsNoTracking().Single(e => e.ProductoId == producto).ChangeVersion;

        var antes = Version();
        await Mover(producto, TipoMovimiento.Venta, 1);
        Assert.True(Version() > antes);

        Assert.False(await db.RegistrosAuditoria.AnyAsync(r => r.Entidad == "MovimientoInventario" || r.Entidad == "Existencia"));
    }

    [Fact]
    public async Task El_ajuste_exige_motivo_y_cantidad()
    {
        var producto = await CrearProductoAsync("INV-AJUSTE");

        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s =>
            s.AjustarAsync(new AjusteInventarioDto(producto, _almacenPrincipal, 5, null, " "), CancellationToken.None)));

        var resultado = await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s =>
            s.AjustarAsync(new AjusteInventarioDto(producto, _almacenPrincipal, 5, 30m, "Inventario inicial"), CancellationToken.None));
        Assert.Equal(5m, resultado.Saldo);
        Assert.Equal(30m, resultado.CostoPromedio);
    }
}
