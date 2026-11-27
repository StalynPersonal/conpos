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
using ConPOS.Comun.Dominio.Promociones;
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

/// <summary>Promociones en el servidor (fase 15) contra PostgreSQL real: panel, réplica a cajas, ventas y reporte.</summary>
public sealed class PromocionesServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private static DateOnly Hoy => HoraDominicana.Fecha(DateTimeOffset.UtcNow);

    private Guid _almacen, _und;
    private ListaPrecioDto _detalle = null!;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 20), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        _almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.EsPrincipal).Id;
        _und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None))).Single(u => u.Codigo == "UND").Id;
        _detalle = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None))).Single(l => l.EsPredeterminada);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<Guid> ProductoAsync(string codigo, decimal precio, decimal costo = 0, decimal existencia = 0)
    {
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, _und, TasaItbis.General, 0, [], [new PrecioDto(_detalle.Id, 0, precio, null)]), CancellationToken.None));
        if (existencia > 0)
        {
            await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
                new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, _almacen, TipoMovimiento.Compra, existencia, costo, "Inicial", null, DateTimeOffset.UtcNow),
                CancellationToken.None));
        }

        return producto;
    }

    private static DatosPromocion Datos(string nombre, TipoPromocion tipo, IReadOnlyList<ReglaPromocion> reglas, int? n = null, int? m = null, decimal? porcentaje = null) =>
        new(nombre, tipo, Hoy.AddDays(-1), null, Promocion.TodosLosDias, null, null, [], [], 0, null, porcentaje, n, m, null, null, null, reglas);

    private Task<GuardadoPromocionDto> CrearAsync(DatosPromocion datos) =>
        servidor.EjecutarAsync<IPromocionService, GuardadoPromocionDto>(s => s.CrearAsync(datos, CancellationToken.None));

    private async Task<(HttpClient Http, Guid Turno, long ProximoE32)> CajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
            (await s.GenerarCodigoRegistroAsync((await s.ListarSucursalesAsync(CancellationToken.None)).First().Id, CancellationToken.None)).Codigo);
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-PROMOS", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        var asignacion = await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), (int)TipoComprobanteFiscal.Consumo, 0)))
            .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>();
        var turno = Guid.CreateVersion7();
        Assert.Equal(EstadosOperacionSync.Procesada, Assert.Single(await EnviarAsync(http, new OperacionSyncRequest(Guid.CreateVersion7(), 1, TiposOperacion.TurnoAbierto,
            DateTimeOffset.UtcNow, Turno: new TurnoSync(turno, Guid.CreateVersion7(), "cajera", "Cajera Promos", 0m, DateTimeOffset.UtcNow.AddHours(-1), false,
                null, null, null, null, null, null, null, [])))).Estado);
        return (http, turno, asignacion!.Asignacion!.Desde);
    }

    private static async Task<IReadOnlyList<ResultadoOperacionSync>> EnviarAsync(HttpClient http, params OperacionSyncRequest[] operaciones)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(operaciones));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados;
    }

    [Fact]
    public async Task El_panel_crea_edita_duplica_y_avisa_cuando_la_oferta_queda_bajo_el_costo()
    {
        var producto = await ProductoAsync("PRO-1", precio: 118m, costo: 80m, existencia: 10);

        var creada = await CrearAsync(Datos("Liquidación PRO-1", TipoPromocion.PrecioEspecial, [new ReglaPromocion(AlcancePromocion.Producto, producto, Precio: 59m)]));
        Assert.Contains(creada.Avisos, a => a.Contains("costo", StringComparison.OrdinalIgnoreCase));

        var guardada = await servidor.EjecutarAsync<IPromocionService, PromocionDto?>(s => s.ObtenerAsync(creada.Id, CancellationToken.None));
        Assert.Equal(("Liquidación PRO-1", true, true), (guardada!.Nombre, guardada.Activa, guardada.VigenteAhora));
        Assert.Equal("PRO-1 · Producto PRO-1", Assert.Single(guardada.Reglas).Nombre);

        // La ficha del producto muestra sus promociones activas.
        var delProducto = await servidor.EjecutarAsync<IPromocionService, IReadOnlyList<PromocionDto>>(s => s.ListarDeProductoAsync(producto, CancellationToken.None));
        Assert.Equal(creada.Id, Assert.Single(delProducto).Id);

        // Sin pérdida ya no avisa.
        var editada = await servidor.EjecutarAsync<IPromocionService, GuardadoPromocionDto>(s => s.ActualizarAsync(creada.Id,
            Datos("Liquidación PRO-1", TipoPromocion.PrecioEspecial, [new ReglaPromocion(AlcancePromocion.Producto, producto, Precio: 110m)]), CancellationToken.None));
        Assert.Empty(editada.Avisos);

        var copia = await servidor.EjecutarAsync<IPromocionService, Guid>(s => s.DuplicarAsync(creada.Id, CancellationToken.None));
        var todas = await servidor.EjecutarAsync<IPromocionService, IReadOnlyList<PromocionDto>>(s => s.ListarAsync(true, CancellationToken.None));
        Assert.Equal(("Liquidación PRO-1 (copia)", false), (todas.Single(p => p.Id == copia).Nombre, todas.Single(p => p.Id == copia).Activa));
        Assert.DoesNotContain(await servidor.EjecutarAsync<IPromocionService, IReadOnlyList<PromocionDto>>(s => s.ListarAsync(false, CancellationToken.None)),
            p => p.Id == copia);

        // Un producto que no existe no se acepta.
        await Assert.ThrowsAsync<DominioException>(() => CrearAsync(
            Datos("Fantasma", TipoPromocion.Porcentaje, [new ReglaPromocion(AlcancePromocion.Producto, Guid.CreateVersion7())], porcentaje: 10)));
    }

    [Fact]
    public async Task Las_cajas_reciben_la_promocion_y_sus_cambios_por_sincronizacion()
    {
        var producto = await ProductoAsync("PRO-2", precio: 50m);
        var caja = await CajaAsync();
        var creada = await CrearAsync(Datos("3x2 PRO-2", TipoPromocion.LleveNPagueM, [new ReglaPromocion(AlcancePromocion.Producto, producto)], n: 3, m: 2));

        var cambios = (await caja.Http.GetFromJsonAsync<CambiosResponse<PromocionSync>>($"{RutasApi.Cambios}/{EntidadesSincronizadas.Promociones}?desde=0&limite=500"))!;
        var replica = Assert.Single(cambios.Elementos, p => p.Id == creada.Id);
        Assert.Equal(((int)TipoPromocion.LleveNPagueM, 3, 2, true), (replica.Tipo, replica.LleveN, replica.PagueM, replica.Activa));
        Assert.Equal(producto, Assert.Single(replica.Reglas).ReferenciaId);

        await servidor.EjecutarAsync<IPromocionService>(s => s.CambiarEstadoAsync(creada.Id, false, CancellationToken.None));
        var despues = (await caja.Http.GetFromJsonAsync<CambiosResponse<PromocionSync>>(
            $"{RutasApi.Cambios}/{EntidadesSincronizadas.Promociones}?desde={replica.ChangeVersion}&limite=500"))!;
        var desactivada = Assert.Single(despues.Elementos);
        Assert.False(desactivada.Activa);
        Assert.True(desactivada.ChangeVersion > replica.ChangeVersion);
    }

    [Fact]
    public async Task La_venta_con_promocion_se_registra_sale_en_el_reporte_y_sin_promocion_conocida_se_rechaza()
    {
        var producto = await ProductoAsync("PRO-3", precio: 118m, costo: 50m, existencia: 20);
        var promocion = await CrearAsync(Datos("3x2 PRO-3", TipoPromocion.LleveNPagueM, [new ReglaPromocion(AlcancePromocion.Producto, producto)], n: 3, m: 2));
        var caja = await CajaAsync();

        VentaSync Venta(long numero, Guid? promocionId, decimal descuento = 118m) => new(Guid.CreateVersion7(), caja.Turno, numero, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajera",
            "Consumidor final", null, (int)TipoComprobanteFiscal.Consumo,
            [new LineaVentaSync(Guid.CreateVersion7(), producto, "PRO-3", "Producto PRO-3", _und, "UND", 3, 3, 118m, 354m, 0, 18, null, null, _detalle.Id,
                DescuentoPromocion: descuento, PromocionId: promocionId, PromocionNombre: "3x2 PRO-3")],
            [new PagoVentaSync((int)MetodoPago.Efectivo, 354m - descuento, null)], 354m - descuento, NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, caja.ProximoE32 + numero - 1));

        var resultados = await EnviarAsync(caja.Http,
            new OperacionSyncRequest(Guid.CreateVersion7(), 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: Venta(1, promocion.Id)),
            new OperacionSyncRequest(Guid.CreateVersion7(), 3, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: Venta(2, Guid.CreateVersion7())),
            new OperacionSyncRequest(Guid.CreateVersion7(), 4, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: Venta(3, promocion.Id, descuento: 200m)));

        Assert.Equal(EstadosOperacionSync.Procesada, resultados[0].Estado);
        Assert.Equal(EstadosOperacionSync.Rechazada, resultados[1].Estado);
        Assert.Contains("promoción que no existe", resultados[1].Error);

        // El servidor recalcula con el mismo motor: un 3x2 de 3 unidades de 118 no puede dar 200 de descuento.
        Assert.Equal(EstadosOperacionSync.Rechazada, resultados[2].Estado);
        Assert.Contains("supera lo que da la promoción (118.00)", resultados[2].Error);

        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            var linea = await db.Ventas.AsNoTracking().Where(v => v.Total == 236m).SelectMany(v => v.Lineas).SingleAsync(l => l.ProductoId == producto);
            Assert.Equal((118m, promocion.Id, 236m), (linea.DescuentoPromocion, linea.PromocionId, linea.Total));
            Assert.Equal(17m, await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == _almacen).Select(e => e.Cantidad).SingleAsync());
        }

        var reporte = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.Promociones, Hoy, Hoy), CancellationToken.None));
        var fila = reporte.Secciones[0].Filas.Single(f => Equals(f[0], "3x2 PRO-3"));
        // Promoción, tipo, ventas, unidades, descuento cedido, venta neta (sin ITBIS), costo, ganancia, margen.
        Assert.Equal(["De línea", 1, 3m, 118m, 200m, 150m, 50m], fila.Skip(1).Take(7));
    }

    [Fact]
    public async Task El_simulador_calcula_con_el_mismo_motor_que_la_caja()
    {
        var bombillo = await ProductoAsync("PRO-4", precio: 100m);
        var cable = await ProductoAsync("PRO-5", precio: 40m);

        var resultado = await servidor.EjecutarAsync<IPromocionService, ResultadoSimulacionDto>(s => s.SimularAsync(
            Datos("2da al 50%", TipoPromocion.SegundaUnidad, [new ReglaPromocion(AlcancePromocion.Producto, bombillo)], n: 2, porcentaje: 50),
            [new LineaSimulacionDto(bombillo, 2), new LineaSimulacionDto(cable, 1)], null, CancellationToken.None));

        Assert.Equal((240m, 50m, 190m), (resultado.Importe, resultado.Descuento, resultado.Total));
        var linea = resultado.Lineas.Single(l => l.Codigo == "PRO-4");
        Assert.Equal(("2da al 50%", 150m), (linea.Promocion, linea.Total));
        Assert.Null(resultado.Lineas.Single(l => l.Codigo == "PRO-5").Promocion);
    }
}
