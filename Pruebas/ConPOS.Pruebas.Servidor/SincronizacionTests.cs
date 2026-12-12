using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Sincronización caja → servidor (operaciones) y servidor → caja (cambios), contra PostgreSQL real.</summary>
public sealed class SincronizacionTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private Guid _almacen, _und, _detalle;

    /// <summary>Próximo número de la secuencia E32 asignada a la caja de la prueba.</summary>
    private long _proximoENcf;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 20), CancellationToken.None));
        _almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None)))
            .Single(a => a.EsPrincipal).Id;
        _und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None)))
            .Single(u => u.Codigo == "UND").Id;
        _detalle = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None)))
            .Single(l => l.EsPredeterminada).Id;
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(HttpClient Http, Guid TerminalId)> RegistrarCajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });

        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-PRUEBA", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);

        // La caja recibe su bloque de e-NCF E32 (asignación de secuencia).
        var asignacion = await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), 32, 0)))
            .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>();
        _proximoENcf = asignacion!.Asignacion!.Desde;
        return (http, id);
    }

    private async Task<Guid> CrearProductoAsync(string codigo, decimal precio = 100m)
    {
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        return await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, _und, TasaItbis.General, 0, [], [new PrecioDto(_detalle, 0, precio, null)]),
            CancellationToken.None));
    }

    private static async Task<CambiosResponse<T>> CambiosAsync<T>(HttpClient http, string entidad, long desde, int limite = 500) =>
        (await http.GetFromJsonAsync<CambiosResponse<T>>($"{RutasApi.Cambios}/{entidad}?desde={desde}&limite={limite}"))!;

    private static async Task<IReadOnlyList<ResultadoOperacionSync>> EnviarAsync(HttpClient http, params OperacionSyncRequest[] operaciones)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(operaciones));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados;
    }

    private static TurnoSync Turno(Guid id, bool cerrado = false) => new(
        id, Guid.CreateVersion7(), "cajero", "Cajero Uno", 1000m, DateTimeOffset.UtcNow.AddHours(-2), cerrado,
        cerrado ? DateTimeOffset.UtcNow : null, cerrado ? "cajero" : null, cerrado ? 1200m : null, cerrado ? 300m : null,
        cerrado ? [new DenominacionSync(1000m, 1), new DenominacionSync(100m, 2)] : [],
        cerrado ? [new CuadreMetodoSync(1, 1200m, 1200m)] : []);   // 1 = Efectivo: esperado 1200, declarado 1200

    private VentaSync Venta(Guid turnoId, Guid productoId, long numero, decimal cantidad = 3, decimal? total = null) => new(
        Guid.CreateVersion7(), turnoId, numero, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajero", "Consumidor final", null, 32,
        [new LineaVentaSync(Guid.CreateVersion7(), productoId, "COD", "Producto", _und, "UND", cantidad, cantidad, 100m, 100m * cantidad, 0, 18, null, null)],
        [new PagoVentaSync(1, 500m, null)],
        total ?? 100m * cantidad,
        NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, _proximoENcf++));

    private async Task<decimal> ExistenciaAsync(Guid producto)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == _almacen).Select(e => e.Cantidad).SingleAsync();
    }

    [Fact]
    public async Task La_caja_recibe_solo_lo_que_cambio_despues_de_su_cursor()
    {
        var (http, _) = await RegistrarCajaAsync();
        var producto = await CrearProductoAsync("SYNC-1");

        var todos = await CambiosAsync<ProductoSync>(http, EntidadesSincronizadas.Productos, 0);
        var mio = Assert.Single(todos.Elementos, p => p.Id == producto);
        var cursor = todos.Elementos.Max(p => p.ChangeVersion);
        Assert.Empty((await CambiosAsync<ProductoSync>(http, EntidadesSincronizadas.Productos, cursor)).Elementos);
        Assert.Contains((await CambiosAsync<UnidadSync>(http, EntidadesSincronizadas.Unidades, 0)).Elementos, u => u.Codigo == "UND");
        Assert.Contains((await CambiosAsync<PrecioSync>(http, EntidadesSincronizadas.Precios, 0)).Elementos, p => p.ProductoId == producto && p.Precio == 100m);

        // Cambia el nombre: llega solo ese producto, con una versión mayor.
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        await servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(producto, new GuardarProductoDto(
            "SYNC-1", null, "Producto renombrado", null, categoria.Id, null, _und, TasaItbis.General, 0, [], [new PrecioDto(_detalle, 0, 100m, null)]),
            CancellationToken.None));

        var cambiado = Assert.Single((await CambiosAsync<ProductoSync>(http, EntidadesSincronizadas.Productos, cursor)).Elementos);
        Assert.Equal("Producto renombrado", cambiado.Nombre);
        Assert.True(cambiado.ChangeVersion > mio.ChangeVersion);
    }

    [Fact]
    public async Task Los_cambios_se_entregan_por_paginas()
    {
        var (http, _) = await RegistrarCajaAsync();

        var pagina = await CambiosAsync<UnidadSync>(http, EntidadesSincronizadas.Unidades, 0, limite: 5);
        var resto = await CambiosAsync<UnidadSync>(http, EntidadesSincronizadas.Unidades, pagina.Elementos.Max(u => u.ChangeVersion), limite: 500);

        Assert.True(pagina.HayMas);
        Assert.Equal(5, pagina.Elementos.Count);
        Assert.False(resto.HayMas);
        Assert.Empty(pagina.Elementos.Select(u => u.Id).Intersect(resto.Elementos.Select(u => u.Id)));
    }

    [Fact]
    public async Task Las_operaciones_de_la_caja_se_aplican_una_sola_vez()
    {
        var (http, terminalId) = await RegistrarCajaAsync();
        var producto = await CrearProductoAsync("SYNC-2");
        await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, _almacen, TipoMovimiento.Compra, 50, 60m, "Compra", null, DateTimeOffset.UtcNow),
            CancellationToken.None));

        var turnoId = Guid.CreateVersion7();
        var venta = Venta(turnoId, producto, 1);
        OperacionSyncRequest[] lote =
        [
            new(Guid.CreateVersion7(), 1, TiposOperacion.TurnoAbierto, DateTimeOffset.UtcNow, Turno: Turno(turnoId)),
            new(Guid.CreateVersion7(), 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: venta),
            new(Guid.CreateVersion7(), 3, TiposOperacion.MovimientoCaja, DateTimeOffset.UtcNow,
                MovimientoCaja: new MovimientoCajaSync(Guid.CreateVersion7(), turnoId, (int)TipoMovimientoCaja.Retiro, 100m, "Retiro", "cajero", "supervisor", DateTimeOffset.UtcNow)),
            new(Guid.CreateVersion7(), 4, TiposOperacion.TurnoCerrado, DateTimeOffset.UtcNow, Turno: Turno(turnoId, cerrado: true)),
        ];

        var primera = await EnviarAsync(http, lote);
        var reenvio = await EnviarAsync(http, lote);

        Assert.All(primera, r => Assert.Equal(EstadosOperacionSync.Procesada, r.Estado));
        Assert.All(reenvio, r => Assert.Equal(EstadosOperacionSync.YaRecibida, r.Estado));
        Assert.Equal(47m, await ExistenciaAsync(producto));

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var guardada = await db.Ventas.Include(v => v.Lineas).Include(v => v.Pagos).SingleAsync(v => v.Id == venta.Id);
        Assert.Equal(300m, guardada.Total);
        Assert.Equal(200m, guardada.Cambio);
        Assert.Equal(terminalId, guardada.TerminalId);

        // La salida usa el Id de la línea (el mismo de la caja) y sale al costo promedio.
        var salida = await db.MovimientosInventario.SingleAsync(m => m.Id == venta.Lineas[0].Id);
        Assert.Equal(TipoMovimiento.Venta, salida.Tipo);
        Assert.Equal(60m, salida.CostoUnitario);

        var turno = await db.Turnos.SingleAsync(t => t.Id == turnoId);
        Assert.Equal(EstadoTurno.Cerrado, turno.Estado);
        Assert.Equal(2, turno.Denominaciones.Count);
        Assert.Equal(1, await db.MovimientosCaja.CountAsync(m => m.TurnoId == turnoId));
        Assert.Equal(4, await db.OperacionesRecibidas.CountAsync(o => o.TerminalId == terminalId));

        var resumen = await servidor.EjecutarAsync<IVentaService, ResumenVentasDto>(s =>
            s.ResumirDiaAsync(DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-4)).DateTime), CancellationToken.None));
        Assert.True(resumen.Total >= 300m);

        // La existencia nueva le llega a la caja en la bajada.
        var existencias = await CambiosAsync<ExistenciaSync>(http, EntidadesSincronizadas.Existencias, 0);
        Assert.Equal(47m, Assert.Single(existencias.Elementos, e => e.ProductoId == producto).Cantidad);
    }

    [Fact]
    public async Task Una_operacion_invalida_se_rechaza_queda_registrada_y_no_frena_las_demas()
    {
        var (http, terminalId) = await RegistrarCajaAsync();
        var producto = await CrearProductoAsync("SYNC-3");
        var turnoId = Guid.CreateVersion7();

        var resultados = await EnviarAsync(http,
            new OperacionSyncRequest(Guid.CreateVersion7(), 1, TiposOperacion.TurnoAbierto, DateTimeOffset.UtcNow, Turno: Turno(turnoId)),
            new OperacionSyncRequest(Guid.CreateVersion7(), 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: Venta(turnoId, producto, 1, total: 999m)),
            new OperacionSyncRequest(Guid.CreateVersion7(), 3, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: Venta(Guid.CreateVersion7(), producto, 2)),
            new OperacionSyncRequest(Guid.CreateVersion7(), 4, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: Venta(turnoId, producto, 3)));

        Assert.Equal(
            [EstadosOperacionSync.Procesada, EstadosOperacionSync.Rechazada, EstadosOperacionSync.Rechazada, EstadosOperacionSync.Procesada],
            resultados.Select(r => r.Estado));
        Assert.Contains("no coincide", resultados[1].Error);
        Assert.Contains("antes que la apertura", resultados[2].Error);

        // Reenviada, la rechazada responde lo mismo (no se reprocesa).
        var reenvio = await EnviarAsync(http, new OperacionSyncRequest(
            resultados[1].Id, 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: Venta(turnoId, producto, 1, total: 999m)));
        Assert.Equal(EstadosOperacionSync.Rechazada, Assert.Single(reenvio).Estado);

        // Un consecutivo salteado (falta del 5 al 9) queda marcado en el panel.
        await EnviarAsync(http, new OperacionSyncRequest(Guid.CreateVersion7(), 10, TiposOperacion.TurnoAbierto, DateTimeOffset.UtcNow, Turno: Turno(Guid.CreateVersion7())));

        var caja = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None)))
            .Single(t => t.Id == terminalId);
        Assert.Equal(2, caja.OperacionesRechazadas);
        Assert.True(caja.HayHuecoSecuencia);

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        Assert.Equal(2, await db.OperacionesRecibidas.CountAsync(o => o.TerminalId == terminalId && o.Estado == EstadoOperacionRecibida.Rechazada));
    }

    [Fact]
    public async Task El_latido_se_ve_en_el_panel_y_una_caja_dada_de_baja_no_sincroniza()
    {
        var (http, terminalId) = await RegistrarCajaAsync();

        var latido = await http.PostAsJsonAsync(RutasApi.Latido, new LatidoRequest("0.2.0", 7, DateTimeOffset.UtcNow.AddSeconds(90), 51200));
        Assert.Equal(HttpStatusCode.NoContent, latido.StatusCode);

        var caja = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None)))
            .Single(t => t.Id == terminalId);
        Assert.Equal("0.2.0", caja.VersionApp);
        Assert.Equal(7, caja.OperacionesPendientes);
        Assert.InRange(caja.DesfaseRelojSegundos!.Value, 80, 100);
        Assert.Equal(51200, caja.DiscoLibreMb);
        Assert.NotNull(caja.UltimaSincronizacion);

        var panel = await (await servidor.CrearClienteAdminAsync()).GetStringAsync("/admin/cajas");
        Assert.Contains("50.0 GB", panel);

        await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(terminalId, CancellationToken.None));
        var rechazo = await http.GetAsync($"{RutasApi.Cambios}/{EntidadesSincronizadas.Productos}?desde=0");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.StatusCode);

        var sinToken = await servidor.CreateClient().GetAsync($"{RutasApi.Cambios}/{EntidadesSincronizadas.Productos}?desde=0");
        Assert.Equal(HttpStatusCode.Unauthorized, sinToken.StatusCode);
    }

    [Fact]
    public async Task Las_versiones_se_confirman_en_el_orden_en_que_se_asignan()
    {
        // Una transacción abierta que ya tomó versión retiene a las siguientes hasta su COMMIT: así una caja
        // nunca lee la versión N+1 y se pierde la N, que se confirmaría después.
        await using var alcanceA = servidor.Services.CreateAsyncScope();
        var dbA = alcanceA.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        await using var transaccion = await dbA.Database.BeginTransactionAsync();
        var marcaA = new Marca($"Marca A {Guid.NewGuid():N}");
        dbA.Marcas.Add(marcaA);
        await dbA.SaveChangesAsync();

        var marcaB = new Marca($"Marca B {Guid.NewGuid():N}");
        var tareaB = Task.Run(async () =>
        {
            await using var alcanceB = servidor.Services.CreateAsyncScope();
            var dbB = alcanceB.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            dbB.Marcas.Add(marcaB);
            await dbB.SaveChangesAsync();
        });

        await Task.Delay(1500);
        Assert.False(tareaB.IsCompleted, "La segunda escritura debió esperar al COMMIT de la primera.");

        await transaccion.CommitAsync();
        await tareaB.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.True(marcaB.ChangeVersion > marcaA.ChangeVersion);
    }
}
