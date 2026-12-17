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

/// <summary>Productos tipo servicio (sin inventario) contra PostgreSQL real: reglas del panel, venta, devolución y kits.</summary>
public sealed class ServiciosServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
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

    private async Task<(HttpClient Http, Guid Turno, long E32, long E34)> CajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-SERV", "0.1.0")))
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
            DateTimeOffset.UtcNow, Turno: new TurnoSync(turno, Guid.CreateVersion7(), "cajera", "Cajera Servicios", 0m, DateTimeOffset.UtcNow.AddHours(-1), false,
                null, null, null, null, [], [])))).Estado);
        return (http, turno, e32, e34);
    }

    private static async Task<IReadOnlyList<ResultadoOperacionSync>> EnviarAsync(HttpClient http, params OperacionSyncRequest[] operaciones)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(operaciones));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados;
    }

    private GuardarProductoDto Servicio(string codigo, decimal precio) => Datos(codigo, precio) with { EsServicio = true };

    [Fact]
    public async Task Un_servicio_no_se_compra_ni_se_cuenta_y_solo_cambia_de_tipo_sin_existencias()
    {
        var flete = await CrearAsync(Servicio("FLE-P", 590m));
        var tubo = await CrearAsync(Datos("TUB-S", 118m));
        var detalle = await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(flete, CancellationToken.None));
        Assert.True(detalle!.EsServicio);
        Assert.Null(detalle.CostoPromedio);   // sin costo de inventario: margen 100 %

        // No lleva inventario: ni compra ni ajuste ni conteo.
        var compra = await Assert.ThrowsAsync<DominioException>(() => CompraAsync(flete, 1, 100m));
        Assert.Contains("servicio", compra.Message);
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IConteoService, Guid>(s =>
            s.CrearAsync(new CrearConteoDto(_almacen, "Conteo del flete", null, [flete]), CancellationToken.None)));
        var conteo = await servidor.EjecutarAsync<IConteoService, Guid>(s =>
            s.CrearAsync(new CrearConteoDto(_almacen, "Conteo general", _categoria, null), CancellationToken.None));
        var lineasConteo = (await servidor.EjecutarAsync<IConteoService, ConteoDto?>(s => s.ObtenerAsync(conteo, CancellationToken.None)))!.Lineas;
        Assert.Contains(lineasConteo, l => l.ProductoId == tubo);
        Assert.DoesNotContain(lineasConteo, l => l.ProductoId == flete);
        await servidor.EjecutarAsync<IConteoService>(s => s.CancelarAsync(conteo, CancellationToken.None));

        // Bien con existencias: no pasa a servicio hasta ajustarlas a cero. Sin existencias, sí (y vuelve).
        await CompraAsync(tubo, 5, 50m);
        var conExistencia = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IProductoService>(s =>
            s.ActualizarAsync(tubo, Servicio("TUB-S", 118m), CancellationToken.None)));
        Assert.Contains("existencias", conExistencia.Message);
        var instalacion = await CrearAsync(Datos("INS-S", 1000m));
        await servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(instalacion, Servicio("INS-S", 1000m), CancellationToken.None));
        Assert.True((await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(instalacion, CancellationToken.None)))!.EsServicio);
        await servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(instalacion, Datos("INS-S", 1000m) with { EsServicio = false }, CancellationToken.None));
        Assert.False((await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(instalacion, CancellationToken.None)))!.EsServicio);

        // Un servicio no es un kit; un kit puede llevar un servicio, pero no solo servicios, y el servicio no limita lo que alcanza.
        await Assert.ThrowsAsync<DominioException>(() => CrearAsync(Servicio("KIT-SV", 500m) with { Componentes = [new ComponenteDto(tubo, 1)] }));
        var soloServicios = await Assert.ThrowsAsync<DominioException>(() => CrearAsync(Datos("KIT-SS", 500m, [new ComponenteDto(flete, 1)])));
        Assert.Contains("servicio", soloServicios.Message);
        var kit = await CrearAsync(Datos("KIT-SI", 800m, [new ComponenteDto(tubo, 1), new ComponenteDto(flete, 1)]));
        Assert.Equal(5m, (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(kit, CancellationToken.None)))!.DisponibleKit);

        // La lista del panel lo marca como servicio.
        var lista = await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s =>
            s.BuscarAsync(new FiltroProductosDto("FLE-P"), CancellationToken.None));
        Assert.True(lista.Elementos.Single(p => p.Codigo == "FLE-P").EsServicio);
    }

    [Fact]
    public async Task Vender_y_devolver_un_servicio_no_mueve_inventario_y_en_un_kit_solo_se_mueven_los_bienes()
    {
        var flete = await CrearAsync(Servicio("FLE-V", 590m));
        var tubo = await CrearAsync(Datos("TUB-SV", 118m));
        await CompraAsync(tubo, 10, 50m);
        var kit = await CrearAsync(Datos("KIT-SVV", 708m, [new ComponenteDto(tubo, 2), new ComponenteDto(flete, 1)]));
        var caja = await CajaAsync();

        var productos = (await caja.Http.GetFromJsonAsync<CambiosResponse<ProductoSync>>($"{RutasApi.Cambios}/{EntidadesSincronizadas.Productos}?desde=0&limite=1000"))!;
        Assert.True(productos.Elementos.Single(p => p.Id == flete).EsServicio);
        Assert.False(productos.Elementos.Single(p => p.Id == tubo).EsServicio);

        var lineaFlete = Guid.CreateVersion7();
        var lineaKit = Guid.CreateVersion7();
        var venta = new VentaSync(Guid.CreateVersion7(), caja.Turno, 1, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajera", "Consumidor final", null,
            (int)TipoComprobanteFiscal.Consumo,
            [
                new LineaVentaSync(lineaFlete, flete, "FLE-V", "Producto FLE-V", _und, "UND", 1, 1, 590m, 590m, 0, 18, null, null, _detalle.Id, EsServicio: true),
                new LineaVentaSync(lineaKit, kit, "KIT-SVV", "Producto KIT-SVV", _und, "UND", 1, 1, 708m, 708m, 0, 18, null, null, _detalle.Id),
            ],
            [new PagoVentaSync((int)MetodoPago.Efectivo, 1298m, null)], 1298m, NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, caja.E32));
        var resultado = Assert.Single(await EnviarAsync(caja.Http, new OperacionSyncRequest(Guid.CreateVersion7(), 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: venta)));
        Assert.True(resultado.Estado == EstadosOperacionSync.Procesada, resultado.Error);

        // Solo bajan los 2 tubos del kit; el flete (suelto o dentro del kit) no deja movimientos ni existencia.
        Assert.Equal((8m, 0m), (await ExistenciaAsync(tubo), await ExistenciaAsync(flete)));
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            Assert.False(await db.MovimientosInventario.AnyAsync(m => m.ProductoId == flete));
            var guardada = await db.Ventas.AsNoTracking().Include(v => v.Lineas).SingleAsync(v => v.Id == venta.Id);
            Assert.True(guardada.Lineas.Single(l => l.Id == lineaFlete).EsServicio);
            Assert.False(guardada.Lineas.Single(l => l.Id == lineaKit).EsServicio);
        }

        // Devolver el flete emite la nota de crédito normal, sin reingreso.
        var devolucion = new DevolucionSync(Guid.CreateVersion7(), caja.Turno, 1, DateTimeOffset.UtcNow, "cajera", "supervisor", "No se hizo el envío", venta.Id,
            (int)FormaReembolso.Efectivo, NumeroENcf.Formatear(TipoComprobanteFiscal.NotaCredito, caja.E34), [new LineaDevolucionSync(lineaFlete, 1)], 590m);
        var devuelta = Assert.Single(await EnviarAsync(caja.Http,
            new OperacionSyncRequest(Guid.CreateVersion7(), 3, TiposOperacion.Devolucion, DateTimeOffset.UtcNow, Devolucion: devolucion)));
        Assert.True(devuelta.Estado == EstadosOperacionSync.Procesada, devuelta.Error);
        Assert.Equal((8m, 0m), (await ExistenciaAsync(tubo), await ExistenciaAsync(flete)));
    }
}
