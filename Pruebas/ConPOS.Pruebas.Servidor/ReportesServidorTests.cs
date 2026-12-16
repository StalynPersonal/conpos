using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Fase 12: reportes consolidados, exportación y formatos 606/607.</summary>
public sealed class ReportesServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private static int _documentos = Random.Shared.Next(1000, 9000) * 10_000;
    private Guid _almacen, _und;
    private ListaPrecioDto _detalle = null!;

    private static DateOnly Hoy => HoraDominicana.Fecha(DateTimeOffset.UtcNow);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 30), CancellationToken.None));
        foreach (var tipo in new[] { TipoComprobanteFiscal.Consumo, TipoComprobanteFiscal.Compras, TipoComprobanteFiscal.GastosMenores })
        {
            await servidor.AsegurarRangoAsync(tipo);
        }

        await servidor.EjecutarAsync<IFacturacionService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionFiscalDto(AmbienteDgii.Pruebas, servidor.CertificadoServidor.Huella, true), CancellationToken.None));
        _almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.EsPrincipal).Id;
        _und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None))).Single(u => u.Codigo == "UND").Id;
        _detalle = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None))).Single(l => l.EsPredeterminada);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<DocumentoReporte> ReporteAsync(TipoReporte tipo, Guid? almacen = null) =>
        servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s => s.GenerarAsync(new SolicitudReporteDto(tipo, Hoy, Hoy, AlmacenId: almacen), CancellationToken.None));

    private static IReadOnlyList<object?> Fila(DocumentoReporte documento, int seccion, object primeraColumna) =>
        documento.Secciones[seccion].Filas.Single(f => Equals(f[0], primeraColumna));

    private async Task<Guid> ProductoAsync(string codigo, decimal existencia, decimal costo, decimal minimo = 0)
    {
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, _und, TasaItbis.General, minimo, [], [new PrecioDto(_detalle.Id, 0, 118m, null)]), CancellationToken.None));
        await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, _almacen, TipoMovimiento.Compra, existencia, costo, "Inicial", null, DateTimeOffset.UtcNow), CancellationToken.None));
        return producto;
    }

    /// <summary>Caja registrada (sin sincronizar todavía) y, si se pide, con su secuencia E32 y su turno abierto.</summary>
    private async Task<(HttpClient Http, int Numero, Guid Turno, long ProximoE32)> CajaAsync(bool operar = true)
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-REPORTES", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        if (!operar)
        {
            return (http, registro.Numero, Guid.Empty, 0);
        }

        var asignacion = await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), (int)TipoComprobanteFiscal.Consumo, 0)))
            .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>();
        var turno = Guid.CreateVersion7();
        await EnviarAsync(http, new OperacionSyncRequest(Guid.CreateVersion7(), 1, TiposOperacion.TurnoAbierto, DateTimeOffset.UtcNow,
            Turno: new TurnoSync(turno, Guid.CreateVersion7(), "cajera", "Cajera Reportes", 0m, DateTimeOffset.UtcNow.AddHours(-1), false, null, null, null, null, [], [])));
        return (http, registro.Numero, turno, asignacion!.Asignacion!.Desde);
    }

    private static async Task EnviarAsync(HttpClient http, params OperacionSyncRequest[] operaciones)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(operaciones));
        respuesta.EnsureSuccessStatusCode();
        Assert.All((await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados, r => Assert.Equal(EstadosOperacionSync.Procesada, r.Estado));
    }

    [Fact]
    public async Task Las_ventas_salen_con_costo_ganancia_margen_lista_de_precios_y_cobro_neto_del_cambio()
    {
        var producto = await ProductoAsync("REP-1", existencia: 50, costo: 60m);
        var caja = await CajaAsync();
        var encf = NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, caja.ProximoE32);
        var venta = new VentaSync(Guid.CreateVersion7(), caja.Turno, 1, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajera", "Consumidor final", null,
            (int)TipoComprobanteFiscal.Consumo,
            [new LineaVentaSync(Guid.CreateVersion7(), producto, "REP-1", "Producto REP-1", _und, "UND", 2, 2, 118m, 236m, 0, 18, null, null, _detalle.Id)],
            [new PagoVentaSync((int)MetodoPago.Efectivo, 300m, null)], 236m, encf);
        await EnviarAsync(caja.Http, new OperacionSyncRequest(Guid.CreateVersion7(), 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: venta));

        var porProducto = Fila(await ReporteAsync(TipoReporte.VentasPorProducto), 0, "REP-1");
        Assert.Equal([2m, 200m, 120m, 80m, 40m], porProducto.Skip(3)); // cantidad, venta sin ITBIS, costo, ganancia, margen %

        var porLista = Fila(await ReporteAsync(TipoReporte.VentasPorListaPrecio), 0, _detalle.Nombre);
        Assert.Equal("Precio de la lista", porLista[1]);

        var porCajero = Fila(await ReporteAsync(TipoReporte.VentasPorCajero), 0, "cajera");
        Assert.Equal(236m, porCajero[2]);

        var cobros = (await ReporteAsync(TipoReporte.VentasPorFormaPago)).Secciones[0];
        Assert.Equal(236m, Fila(new DocumentoReporte("", "", "", default, [], [cobros]), 0, "Efectivo")[2]); // 300 recibidos − 64 de cambio

        var periodo = await ReporteAsync(TipoReporte.VentasPorPeriodo);
        Assert.Equal(1, periodo.Secciones[0].Filas[0][1]);
        Assert.Equal(40m, periodo.Secciones[0].Totales![^1]);

        // 607: la venta con su e-NCF, la base sin ITBIS y el efectivo neto del cambio.
        var archivo = await servidor.EjecutarAsync<IReportesService, ArchivoDto>(s => s.Generar607Async(Hoy.Year, Hoy.Month, CancellationToken.None));
        var linea = Encoding.ASCII.GetString(archivo.Contenido).Split("\r\n").Single(l => l.Contains(encf)).Split('|');
        Assert.Equal(["200.00", "36.00"], linea[7..9]);
        Assert.Equal("236.00", linea[16]);
        Assert.Equal("607_101000000_" + Hoy.ToString("yyyyMM") + ".txt", archivo.Nombre);
    }

    [Fact]
    public async Task Sin_el_permiso_de_costos_el_reporte_quita_costo_ganancia_y_margen()
    {
        var producto = await ProductoAsync("REP-COST", existencia: 50, costo: 60m);
        var caja = await CajaAsync();
        var encf = NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, caja.ProximoE32);
        var venta = new VentaSync(Guid.CreateVersion7(), caja.Turno, 1, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajera", "Consumidor final", null,
            (int)TipoComprobanteFiscal.Consumo,
            [new LineaVentaSync(Guid.CreateVersion7(), producto, "REP-COST", "Producto REP-COST", _und, "UND", 2, 2, 118m, 236m, 0, 18, null, null, _detalle.Id)],
            [new PagoVentaSync((int)MetodoPago.Efectivo, 236m, null)], 236m, encf);
        await EnviarAsync(caja.Http, new OperacionSyncRequest(Guid.CreateVersion7(), 2, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: venta));

        var conCostos = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.VentasPorProducto, Hoy, Hoy, IncluirCostos: true), CancellationToken.None));
        var sinCostos = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.VentasPorProducto, Hoy, Hoy, IncluirCostos: false), CancellationToken.None));

        var seccion = sinCostos.Secciones[0];
        Assert.DoesNotContain(seccion.Columnas, c => c.Titulo is "Costo" or "Ganancia" or "Margen");
        Assert.Contains(seccion.Columnas, c => c.Titulo == "Venta neta");
        Assert.True(conCostos.Secciones[0].Columnas.Count > seccion.Columnas.Count);
        // Cada fila y el total siguen alineados con sus columnas tras quitar las celdas de costo.
        Assert.All(seccion.Filas, f => Assert.Equal(seccion.Columnas.Count, f.Count));
        Assert.Equal(seccion.Columnas.Count, seccion.Totales!.Count);

        // El inventario valorizado pierde "Costo promedio" y "Valor".
        var valorizado = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.InventarioValorizado, Hoy, Hoy, AlmacenId: _almacen, IncluirCostos: false), CancellationToken.None));
        Assert.DoesNotContain(valorizado.Secciones[0].Columnas, c => c.Titulo is "Costo promedio" or "Valor");
    }

    [Fact]
    public async Task Todos_los_reportes_se_generan_y_se_exportan_a_excel_y_pdf()
    {
        await ProductoAsync("REP-2", existencia: 5, costo: 10m);
        var catalogo = await servidor.EjecutarAsync<IReportesService, IReadOnlyList<DefinicionReporteDto>>(s => Task.FromResult(s.Catalogo));

        foreach (var definicion in catalogo)
        {
            foreach (var agrupacion in definicion.UsaAgrupacion ? new[] { AgrupacionPeriodo.Dia, AgrupacionPeriodo.Mes } : [AgrupacionPeriodo.Dia])
            {
                var solicitud = new SolicitudReporteDto(definicion.Tipo, Hoy.AddDays(-30), Hoy, agrupacion);
                var documento = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s => s.GenerarAsync(solicitud, CancellationToken.None));
                Assert.Equal(definicion.Nombre, documento.Titulo);
                Assert.NotEmpty(documento.Secciones);
                Assert.All(documento.Secciones, s => Assert.All(s.Filas, f => Assert.Equal(s.Columnas.Count, f.Count)));

                var excel = await servidor.EjecutarAsync<IReportesService, ArchivoDto>(s => s.ExportarAsync(solicitud, FormatoExportacion.Excel, CancellationToken.None));
                var pdf = await servidor.EjecutarAsync<IReportesService, ArchivoDto>(s => s.ExportarAsync(solicitud, FormatoExportacion.Pdf, CancellationToken.None));
                Assert.Equal("PK", Encoding.ASCII.GetString(excel.Contenido, 0, 2));
                Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf.Contenido, 0, 4));
            }
        }

        await Assert.ThrowsAsync<Comun.Dominio.Excepciones.DominioException>(() => servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.VentasPorPeriodo, Hoy, Hoy.AddDays(-1)), CancellationToken.None)));
    }

    [Fact]
    public async Task El_inventario_valorizado_y_la_reposicion_usan_el_costo_promedio_y_el_minimo()
    {
        await ProductoAsync("REP-3", existencia: 3, costo: 60m, minimo: 10);

        var valorizado = await ReporteAsync(TipoReporte.InventarioValorizado, _almacen);
        var reposicion = await ReporteAsync(TipoReporte.Reposicion);

        var fila = (await ReporteAsync(TipoReporte.InventarioValorizado)).Secciones[0].Filas.Single(f => Equals(f[1], "REP-3"));
        Assert.Equal([3m, 60m, 180m], fila.Skip(4));
        var almacen = (await AlmacenAsync()).Nombre;
        Assert.All(valorizado.Secciones[0].Filas, f => Assert.Equal(almacen, f[0]));
        Assert.Equal([3m, 10m, 7m], Fila(reposicion, 0, "REP-3").Skip(3)); // existencia, mínimo, faltante
    }

    private async Task<AlmacenDto> AlmacenAsync() =>
        (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.Id == _almacen);

    [Fact]
    public async Task El_606_incluye_las_compras_con_NCF_el_E41_con_retencion_y_los_gastos()
    {
        var formal = await servidor.EjecutarAsync<IComprasService, Guid>(s => s.CrearSuplidorAsync(
            new GuardarSuplidorDto("Ferretera Mayorista", $"1{Interlocked.Increment(ref _documentos):D8}", null, null, null, 0, false, true), CancellationToken.None));
        var informal = await servidor.EjecutarAsync<IComprasService, Guid>(s => s.CrearSuplidorAsync(
            new GuardarSuplidorDto("Blocks Juan", $"001{Interlocked.Increment(ref _documentos):D8}", null, null, null, 0, true, true, 1, 15m), CancellationToken.None));
        // La retención por defecto queda en la ficha del suplidor (la recepción la propone).
        var ficha = (await servidor.EjecutarAsync<IComprasService, IReadOnlyList<SuplidorDto>>(s => s.ListarSuplidoresAsync(null, CancellationToken.None)))
            .Single(s => s.Id == informal);
        Assert.Equal((1, 15m), (ficha.TipoRetencionIsr, ficha.PorcentajeIsr));
        var producto = await ProductoAsync("REP-4", existencia: 1, costo: 10m);

        RegistrarRecepcionDto Recepcion(Guid suplidor, ComprobanteCompra comprobante, string? ncf) => new(
            suplidor, null, _almacen, comprobante, ncf, Hoy, CondicionPago.Contado, null, TiposBienServicio.CostoDeVenta, 15m, false, null,
            [new LineaRecepcionDto(producto, 10, 100m)], null, 1);
        await servidor.EjecutarAsync<IComprasService, RecepcionDto>(s => s.RegistrarRecepcionAsync(Recepcion(formal, ComprobanteCompra.DelSuplidor, "B0100000777"), CancellationToken.None));
        var e41 = await servidor.EjecutarAsync<IComprasService, RecepcionDto>(s => s.RegistrarRecepcionAsync(Recepcion(informal, ComprobanteCompra.CompraE41, null), CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<IFinanzasService, IReadOnlyList<CategoriaGastoDto>>(s => s.ListarCategoriasGastoAsync(CancellationToken.None))).First(c => c.Nombre == "Agua");
        var e43 = await servidor.EjecutarAsync<IFinanzasService, GastoDto>(s => s.RegistrarGastoAsync(new RegistrarGastoDto(
            categoria.Id, "Botellones", "Don Pedro", null, ComprobanteCompra.GastoMenorE43, null, 150m, 0, MetodoPagoGasto.Efectivo, null, null), CancellationToken.None));
        await servidor.EjecutarAsync<IFinanzasService, GastoDto>(s => s.RegistrarGastoAsync(new RegistrarGastoDto(
            categoria.Id, "Agua del mes", "Acueducto", "101000001", ComprobanteCompra.DelSuplidor, "B0100000888", 1000m, 180m, MetodoPagoGasto.Transferencia,
            null, null), CancellationToken.None));
        await servidor.EjecutarAsync<IFinanzasService, GastoDto>(s => s.RegistrarGastoAsync(new RegistrarGastoDto(
            categoria.Id, "Propina", null, null, ComprobanteCompra.Ninguno, null, 50m, 0, MetodoPagoGasto.Efectivo, null, null), CancellationToken.None));

        var archivo = await servidor.EjecutarAsync<IReportesService, ArchivoDto>(s => s.Generar606Async(Hoy.Year, Hoy.Month, CancellationToken.None));
        var lineas = Encoding.ASCII.GetString(archivo.Contenido).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.StartsWith($"606|101000000|{Hoy:yyyyMM}|", lineas[0]);
        Assert.Equal(lineas.Length - 1, int.Parse(lineas[0].Split('|')[3]));
        var compra = lineas.Single(l => l.Contains("B0100000777")).Split('|');
        Assert.Equal(["09", "B0100000777"], compra[2..4]);
        Assert.Equal(["0.00", "1000.00", "1000.00", "180.00"], compra[7..11]);
        var informalLinea = lineas.Single(l => l.Contains(e41.ENcf!)).Split('|');
        Assert.Equal(["2", "180.00", "180.00"], [informalLinea[1], informalLinea[10], informalLinea[11]]); // cédula, ITBIS facturado y retenido
        Assert.Equal(["01", "150.00"], informalLinea[16..18]); // alquileres, 15 % de ISR
        var menor = lineas.Single(l => l.Contains(e43.ENcf!)).Split('|');
        Assert.Equal("101000000", menor[0]); // el E43 lo emite la propia empresa
        Assert.Equal(["150.00", "0.00"], menor[7..9]); // servicio
        var gasto = lineas.Single(l => l.Contains("B0100000888")).Split('|');
        Assert.Equal("02", gasto[22]); // transferencia
        Assert.DoesNotContain(lineas, l => l.Contains("Propina"));
    }

    [Fact]
    public async Task Los_reportes_advierten_las_cajas_que_no_han_sincronizado()
    {
        var caja = await CajaAsync(operar: false);

        var documento = await ReporteAsync(TipoReporte.VentasPorPeriodo);

        Assert.Contains(documento.Avisos, a => a.StartsWith($"Faltan datos de Caja {caja.Numero} (") && a.Contains("nunca ha sincronizado"));
        Assert.Empty((await ReporteAsync(TipoReporte.Sincronizacion)).Avisos);
    }

    [Fact]
    public async Task Las_descargas_exigen_sesion_y_entregan_excel_pdf_y_606()
    {
        var anonimo = servidor.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var url = $"/reportes/exportar?tipo={(int)TipoReporte.VentasPorProducto}&formato=xlsx&desde={Hoy:yyyy-MM-dd}&hasta={Hoy:yyyy-MM-dd}&agrupacion=1";
        var sinSesion = await anonimo.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, sinSesion.StatusCode);
        Assert.Contains("/cuenta/entrar", sinSesion.Headers.Location!.OriginalString);

        var admin = await servidor.CrearClienteAdminAsync();
        var excel = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
        Assert.Equal(ExportadorExcel.TipoContenido, excel.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("ventas-por-producto-", excel.Content.Headers.ContentDisposition!.FileNameStar ?? excel.Content.Headers.ContentDisposition.FileName);

        var pdf = await admin.GetAsync(url.Replace("formato=xlsx", "formato=pdf"));
        Assert.Equal("%PDF", Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(), 0, 4));

        var formato606 = await admin.GetAsync($"/reportes/dgii/606?anio={Hoy.Year}&mes={Hoy.Month}");
        Assert.StartsWith("606|", await formato606.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/reportes/dgii/607?anio={Hoy.Year}&mes=13")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.GetAsync(url.Replace($"hasta={Hoy:yyyy-MM-dd}", $"hasta={Hoy.AddDays(-2):yyyy-MM-dd}"))).StatusCode);
    }
}
