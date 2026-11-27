using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Kits en el servidor (fase 16) contra PostgreSQL real: panel, réplica, venta y devolución por componentes, costo.</summary>
public sealed class KitsServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private static DateOnly Hoy => HoraDominicana.Fecha(DateTimeOffset.UtcNow);

    private Guid _almacen, _und, _categoria;
    private ListaPrecioDto _detalle = null!;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 20), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.NotaCredito);
        _almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.EsPrincipal).Id;
        _und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None))).Single(u => u.Codigo == "UND").Id;
        _detalle = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None))).Single(l => l.EsPredeterminada);
        _categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First().Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private GuardarProductoDto Datos(string codigo, decimal precio, IReadOnlyList<ComponenteDto>? componentes = null) =>
        new(codigo, null, $"Producto {codigo}", null, _categoria, null, _und, TasaItbis.General, 0, [], [new PrecioDto(_detalle.Id, 0, precio, null)], componentes);

    private Task<Guid> CrearAsync(GuardarProductoDto datos) =>
        servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(datos, CancellationToken.None));

    private Task<ResultadoMovimientoDto> CompraAsync(Guid producto, decimal cantidad, decimal costo) =>
        servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, _almacen, TipoMovimiento.Compra, cantidad, costo, "Inicial", null, DateTimeOffset.UtcNow),
            CancellationToken.None));

    private async Task<decimal> ExistenciaAsync(Guid producto)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == _almacen).Select(e => e.Cantidad).SingleOrDefaultAsync();
    }

    /// <summary>Tubo (costo 50) y codo (costo 10), con existencia; kit de plomería = 2 tubos + 4 codos.</summary>
    private async Task<(Guid Kit, Guid Tubo, Guid Codo)> KitDePlomeriaAsync(string sufijo)
    {
        var tubo = await CrearAsync(Datos($"TUB-{sufijo}", 118m));
        var codo = await CrearAsync(Datos($"COD-{sufijo}", 23.6m));
        await CompraAsync(tubo, 20, 50m);
        await CompraAsync(codo, 30, 10m);
        var kit = await CrearAsync(Datos($"KIT-{sufijo}", 354m, [new ComponenteDto(tubo, 2), new ComponenteDto(codo, 4)]));
        return (kit, tubo, codo);
    }

    private async Task<(HttpClient Http, Guid Turno, long E32, long E34)> CajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
            (await s.GenerarCodigoRegistroAsync((await s.ListarSucursalesAsync(CancellationToken.None)).First().Id, CancellationToken.None)).Codigo);
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-KITS", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        async Task<long> SecuenciaAsync(TipoComprobanteFiscal tipo) =>
            (await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), (int)tipo, 0)))
                .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>())!.Asignacion!.Desde;
        var e32 = await SecuenciaAsync(TipoComprobanteFiscal.Consumo);
        var e34 = await SecuenciaAsync(TipoComprobanteFiscal.NotaCredito);
        var turno = Guid.CreateVersion7();
        Assert.Equal(EstadosOperacionSync.Procesada, Assert.Single(await EnviarAsync(http, new OperacionSyncRequest(Guid.CreateVersion7(), 1, TiposOperacion.TurnoAbierto,
            DateTimeOffset.UtcNow, Turno: new TurnoSync(turno, Guid.CreateVersion7(), "cajera", "Cajera Kits", 0m, DateTimeOffset.UtcNow.AddHours(-1), false,
                null, null, null, null, null, null, null, [])))).Estado);
        return (http, turno, e32, e34);
    }

    private static async Task<IReadOnlyList<ResultadoOperacionSync>> EnviarAsync(HttpClient http, params OperacionSyncRequest[] operaciones)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(operaciones));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados;
    }

    [Fact]
    public async Task El_panel_arma_el_kit_y_muestra_cuantos_alcanzan_con_las_reglas_de_kits()
    {
        var (kit, tubo, codo) = await KitDePlomeriaAsync("P");

        var detalle = await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(kit, CancellationToken.None));
        Assert.True(detalle!.EsKit);
        Assert.Equal([(tubo, 2m, 20m), (codo, 4m, 30m)], detalle.Componentes!.OrderBy(c => c.Cantidad).Select(c => (c.ProductoId, c.Cantidad, c.Existencia)));
        Assert.Equal(7m, detalle.DisponibleKit);   // codos: 30 / 4 = 7.5

        // Un kit no lleva inventario propio: no se compra ni se ajusta.
        var compra = await Assert.ThrowsAsync<DominioException>(() => CompraAsync(kit, 5, 100m));
        Assert.Contains("kit", compra.Message);

        // Tampoco se cuenta: el conteo por categoría lo deja fuera y pedirlo directo se rechaza.
        var conteo = await servidor.EjecutarAsync<IConteoService, Guid>(s =>
            s.CrearAsync(new CrearConteoDto(_almacen, "Conteo general", _categoria, null), CancellationToken.None));
        var lineasConteo = (await servidor.EjecutarAsync<IConteoService, ConteoDto?>(s => s.ObtenerAsync(conteo, CancellationToken.None)))!.Lineas;
        Assert.Contains(lineasConteo, l => l.ProductoId == tubo);
        Assert.DoesNotContain(lineasConteo, l => l.ProductoId == kit);
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IConteoService, Guid>(s =>
            s.CrearAsync(new CrearConteoDto(_almacen, "Conteo del kit", null, [kit]), CancellationToken.None)));
        await servidor.EjecutarAsync<IConteoService>(s => s.CancelarAsync(conteo, CancellationToken.None));

        // Un kit puede contener otro kit: cuenta con los componentes finales (2 tubos + 4 codos + 2 codos sueltos).
        var doble = await CrearAsync(Datos("KIT-DOBLE", 500m, [new ComponenteDto(kit, 1), new ComponenteDto(codo, 2)]) with { StockMinimo = 10 });
        var detalleDoble = await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(doble, CancellationToken.None));
        Assert.Equal(5m, detalleDoble!.DisponibleKit);   // codos: 30 / 6
        Assert.Equal(7m, detalleDoble.Componentes!.Single(c => c.ProductoId == kit).Existencia);   // el kit de adentro alcanza para 7

        // Pero no puede contenerse a sí mismo, ni dentro de otro kit.
        var ciclo = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IProductoService>(s =>
            s.ActualizarAsync(kit, Datos("KIT-P", 354m, [new ComponenteDto(tubo, 2), new ComponenteDto(doble, 1)]), CancellationToken.None)));
        Assert.Contains("sí mismo", ciclo.Message);

        // La lista del panel lo marca como kit; los reportes de inventario dicen cuántos alcanzan y cuál reponer.
        var lista = await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s =>
            s.BuscarAsync(new FiltroProductosDto("KIT-"), CancellationToken.None));
        Assert.All(lista.Elementos.Where(p => p.Codigo.StartsWith("KIT-")), p => Assert.True(p.EsKit));
        var valorizado = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.InventarioValorizado, Hoy, Hoy, AlmacenId: _almacen), CancellationToken.None));
        var filaKit = valorizado.Secciones[2].Filas.Single(f => Equals(f[1], "KIT-P"));
        Assert.Equal([7m, 140m], filaKit.Skip(3).Take(2));   // alcanza 7; costo 2 × 50 + 4 × 10
        var reposicion = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.Reposicion, Hoy, Hoy, AlmacenId: _almacen), CancellationToken.None));
        var aReponer = reposicion.Secciones[2].Filas.Single(f => Equals(f[0], "KIT-DOBLE"));
        Assert.Equal([5m, 10m], aReponer.Skip(3).Take(2));
        Assert.Contains("COD-P", (string)aReponer[5]!);

        // Un producto con existencia no se convierte en kit (quedaría inventario congelado).
        var pegamento = await CrearAsync(Datos("PEG-P", 150m));
        await CompraAsync(pegamento, 3, 70m);
        var conExistencia = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IProductoService>(s =>
            s.ActualizarAsync(pegamento, Datos("PEG-P", 150m, [new ComponenteDto(codo, 1)]), CancellationToken.None)));
        Assert.Contains("existencia", conExistencia.Message);
    }

    [Fact]
    public async Task Vender_y_devolver_un_kit_mueve_sus_componentes_una_sola_vez_y_el_costo_es_el_de_los_componentes()
    {
        var (kit, tubo, codo) = await KitDePlomeriaAsync("V");
        var caja = await CajaAsync();

        // La caja recibe el kit y sus componentes.
        var productos = (await caja.Http.GetFromJsonAsync<CambiosResponse<ProductoSync>>($"{RutasApi.Cambios}/{EntidadesSincronizadas.Productos}?desde=0&limite=1000"))!;
        Assert.True(productos.Elementos.Single(p => p.Id == kit).EsKit);
        var componentes = (await caja.Http.GetFromJsonAsync<CambiosResponse<ComponenteKitSync>>($"{RutasApi.Cambios}/{EntidadesSincronizadas.Componentes}?desde=0&limite=1000"))!;
        Assert.Equal(2, componentes.Elementos.Count(c => c.KitId == kit));

        var lineaId = Guid.CreateVersion7();
        var venta = new VentaSync(Guid.CreateVersion7(), caja.Turno, 1, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajera", "Consumidor final", null,
            (int)TipoComprobanteFiscal.Consumo,
            [new LineaVentaSync(lineaId, kit, "KIT-V", "Producto KIT-V", _und, "UND", 2, 2, 354m, 708m, 0, 18, null, null, _detalle.Id)],
            [new PagoVentaSync((int)MetodoPago.Efectivo, 708m, null)], 708m, NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, caja.E32));
        var operacion = new OperacionSyncRequest(Guid.CreateVersion7(), 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: venta);

        Assert.Equal(EstadosOperacionSync.Procesada, Assert.Single(await EnviarAsync(caja.Http, operacion)).Estado);
        Assert.Equal((16m, 22m, 0m), (await ExistenciaAsync(tubo), await ExistenciaAsync(codo), await ExistenciaAsync(kit)));

        // Reenviar no duplica (Id determinístico por línea y componente).
        Assert.Equal(EstadosOperacionSync.YaRecibida, Assert.Single(await EnviarAsync(caja.Http, operacion)).Estado);
        Assert.Equal((16m, 22m), (await ExistenciaAsync(tubo), await ExistenciaAsync(codo)));

        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            var movimientos = await db.MovimientosInventario.AsNoTracking().Where(m => m.OrigenLineaId == lineaId).ToListAsync();
            Assert.Equal(
                [(InventarioKits.IdMovimiento(lineaId, codo), 8m), (InventarioKits.IdMovimiento(lineaId, tubo), 4m)],
                movimientos.OrderBy(m => m.Cantidad == 4m).Select(m => (m.Id, m.Cantidad)));
        }

        // Costo de la línea del kit = 2 × (2 × 50 + 4 × 10) = 280; venta sin ITBIS 600.
        var porProducto = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.VentasPorProducto, Hoy, Hoy), CancellationToken.None));
        Assert.Equal([2m, 600m, 280m, 320m], porProducto.Secciones[0].Filas.Single(f => Equals(f[0], "KIT-V")).Skip(3).Take(4));

        // Devolver 1 kit reingresa la mitad de lo que salió.
        var devolucion = new DevolucionSync(Guid.CreateVersion7(), caja.Turno, 1, DateTimeOffset.UtcNow, "cajera", "supervisor", "Incompleto", venta.Id,
            (int)FormaReembolso.Efectivo, NumeroENcf.Formatear(TipoComprobanteFiscal.NotaCredito, caja.E34), [new LineaDevolucionSync(lineaId, 1)], 354m);
        var resultado = Assert.Single(await EnviarAsync(caja.Http,
            new OperacionSyncRequest(Guid.CreateVersion7(), 3, TiposOperacion.Devolucion, DateTimeOffset.UtcNow, Devolucion: devolucion)));
        Assert.True(resultado.Estado == EstadosOperacionSync.Procesada, resultado.Error);
        Assert.Equal((18m, 26m, 0m), (await ExistenciaAsync(tubo), await ExistenciaAsync(codo), await ExistenciaAsync(kit)));
    }
}
