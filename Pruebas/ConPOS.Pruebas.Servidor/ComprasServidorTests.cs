using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Reportes;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Fase 11: compras y recepción, cuentas por pagar y gastos (con E41 y E43 emitidos por el servidor).</summary>
public sealed class ComprasServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private static int _documentos = Random.Shared.Next(1000, 9000) * 10_000;
    private Guid _almacen, _und, _detalle;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 30), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Compras);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.GastosMenores);
        await servidor.EjecutarAsync<IFacturacionService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionFiscalDto(AmbienteDgii.Pruebas, servidor.CertificadoServidor.Huella, true), CancellationToken.None));

        _almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.EsPrincipal).Id;
        _und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None))).Single(u => u.Codigo == "UND").Id;
        _detalle = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None))).Single(l => l.EsPredeterminada).Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static string Documento() => $"001{Interlocked.Increment(ref _documentos):D8}";

    private Task<T> Compras<T>(Func<IComprasService, Task<T>> accion) => servidor.EjecutarAsync(accion);

    private Task<T> Finanzas<T>(Func<IFinanzasService, Task<T>> accion) => servidor.EjecutarAsync(accion);

    private Task<Guid> SuplidorAsync(string nombre, bool informal = false, int diasCredito = 30, TipoSuplidor tipo = TipoSuplidor.Mercancia) =>
        Compras(s => s.CrearSuplidorAsync(new GuardarSuplidorDto(nombre, Documento(), null, null, null, diasCredito, informal, true, Tipo: tipo), CancellationToken.None));

    private async Task<Guid> ProductoAsync(string codigo, decimal existencia = 0, decimal costo = 0)
    {
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, _und, TasaItbis.General, 0, [], [new PrecioDto(_detalle, 0, 236m, null)]), CancellationToken.None));
        if (existencia > 0)
        {
            await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
                new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, _almacen, TipoMovimiento.Compra, existencia, costo, "Inicial", null, DateTimeOffset.UtcNow), CancellationToken.None));
        }

        return producto;
    }

    private async Task<(decimal Cantidad, decimal Costo)> ExistenciaAsync(Guid producto)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var e = await db.Existencias.AsNoTracking().SingleOrDefaultAsync(e => e.ProductoId == producto && e.AlmacenId == _almacen);
        return e is null ? (0m, 0m) : (e.Cantidad, e.CostoPromedio);
    }

    private RegistrarRecepcionDto Recepcion(Guid suplidor, Guid? orden, CondicionPago condicion, params LineaRecepcionDto[] lineas) => new(
        suplidor, orden, _almacen, ComprobanteCompra.DelSuplidor, "B0100000123", DateOnly.FromDateTime(DateTime.Today), condicion, null, TiposBienServicio.CostoDeVenta,
        0, false, null, lineas);

    [Fact]
    public async Task La_recepcion_contra_la_orden_entra_al_inventario_y_recalcula_el_costo_promedio()
    {
        var suplidor = await SuplidorAsync("Distribuidora Uno");
        var producto = await ProductoAsync("COMP-1", existencia: 50, costo: 60m);
        var orden = await Compras(s => s.CrearOrdenAsync(new CrearOrdenDto(suplidor, _almacen, "Pedido semanal", [new LineaOrdenDto(producto, 20, 100m)]), CancellationToken.None));

        var primera = await Compras(s => s.RegistrarRecepcionAsync(Recepcion(suplidor, orden, CondicionPago.Contado, new LineaRecepcionDto(producto, 10, 100m)), CancellationToken.None));

        Assert.Equal(1000m, primera.Subtotal);
        Assert.Equal(180m, primera.Itbis);
        Assert.Equal(1180m, primera.APagar);
        Assert.Equal("B0100000123", primera.Ncf);
        var (cantidad, costo) = await ExistenciaAsync(producto);
        Assert.Equal(60m, cantidad);
        Assert.Equal(decimal.Round((50 * 60m + 10 * 100m) / 60, 4), decimal.Round(costo, 4)); // costo sin ITBIS

        var parcial = (await Compras(s => s.ListarOrdenesAsync(true, CancellationToken.None))).Single(o => o.Id == orden);
        Assert.Equal(EstadoOrdenCompra.Parcial, parcial.Estado);
        Assert.Equal(10m, parcial.Lineas.Single().Pendiente);
        // La orden muestra el ITBIS estimado (18 % de 2,000) y el total con ITBIS, igual que la recepción.
        Assert.Equal((2000m, 360m, 2360m), (parcial.TotalEsperado, parcial.ItbisEstimado, parcial.TotalConItbis));

        await Compras(s => s.RegistrarRecepcionAsync(Recepcion(suplidor, orden, CondicionPago.Contado, new LineaRecepcionDto(producto, 10, 100m)), CancellationToken.None));
        Assert.DoesNotContain(await Compras(s => s.ListarOrdenesAsync(true, CancellationToken.None)), o => o.Id == orden);
        Assert.Empty((await Finanzas(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None))).Pendientes); // fue de contado
    }

    [Fact]
    public async Task La_orden_guarda_la_condicion_y_el_tipo_606_esperados()
    {
        var suplidor = await SuplidorAsync("Ferretería del Sur");
        var producto = await ProductoAsync("OC-606");
        var orden = await Compras(s => s.CrearOrdenAsync(
            new CrearOrdenDto(suplidor, _almacen, "A crédito", [new LineaOrdenDto(producto, 5, 80m)], CondicionPago.Credito, 10), CancellationToken.None));

        var dto = (await Compras(s => s.ListarOrdenesAsync(true, CancellationToken.None))).Single(o => o.Id == orden);
        Assert.Equal((CondicionPago.Credito, 10), (dto.Condicion, dto.TipoBienServicio));

        await servidor.EjecutarAsync<IComprasService>(s => s.EditarOrdenAsync(
            new EditarOrdenDto(orden, suplidor, _almacen, "ajustada", [new LineaOrdenDto(producto, 5, 80m)], CondicionPago.Contado, 4), CancellationToken.None));
        var editada = (await Compras(s => s.ListarOrdenesAsync(true, CancellationToken.None))).Single(o => o.Id == orden);
        Assert.Equal((CondicionPago.Contado, 4), (editada.Condicion, editada.TipoBienServicio));
    }

    [Fact]
    public async Task El_reporte_de_proximos_a_vencer_lista_los_productos_con_vencimiento_de_la_recepcion()
    {
        var suplidor = await SuplidorAsync("Lácteos del Este");
        var pronto = await ProductoAsync("VEN-PRONTO");
        var lejano = await ProductoAsync("VEN-LEJANO");
        var sinFecha = await ProductoAsync("VEN-NINGUNO");
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        var dto = Recepcion(suplidor, null, CondicionPago.Contado,
            new LineaRecepcionDto(pronto, 30, 20m, hoy.AddDays(10)),
            new LineaRecepcionDto(lejano, 10, 50m, hoy.AddDays(200)),
            new LineaRecepcionDto(sinFecha, 5, 15m)) with { Referencia = "CONDUCE-77" };
        var recepcion = await Compras(s => s.RegistrarRecepcionAsync(dto, CancellationToken.None));

        var treintaDias = await Compras(s => s.ListarProductosPorVencerAsync(30, null, false, CancellationToken.None));
        var fila = Assert.Single(treintaDias, p => p.Codigo == "VEN-PRONTO");
        Assert.Equal(10, fila.DiasParaVencer);
        Assert.Equal(30m, fila.Cantidad);
        Assert.Equal(recepcion.Numero, fila.Recepcion);
        Assert.Equal("CONDUCE-77", fila.Referencia);
        Assert.DoesNotContain(treintaDias, p => p.Codigo == "VEN-LEJANO");   // vence en 200 días
        Assert.DoesNotContain(treintaDias, p => p.Codigo == "VEN-NINGUNO");  // sin fecha de vencimiento
        Assert.Contains(await Compras(s => s.ListarProductosPorVencerAsync(365, null, false, CancellationToken.None)), p => p.Codigo == "VEN-LEJANO");

        // Los ya vencidos solo aparecen si se piden.
        var vencido = await ProductoAsync("VEN-VENCIDO");
        await Compras(s => s.RegistrarRecepcionAsync(Recepcion(suplidor, null, CondicionPago.Contado, new LineaRecepcionDto(vencido, 2, 10m, hoy.AddDays(-5))), CancellationToken.None));
        Assert.DoesNotContain(await Compras(s => s.ListarProductosPorVencerAsync(30, null, false, CancellationToken.None)), p => p.Codigo == "VEN-VENCIDO");
        Assert.Equal(-5, Assert.Single(await Compras(s => s.ListarProductosPorVencerAsync(30, null, true, CancellationToken.None)), p => p.Codigo == "VEN-VENCIDO").DiasParaVencer);
    }

    [Fact]
    public async Task El_listado_de_recepciones_trae_las_lineas_y_el_almacen_para_el_detalle()
    {
        var suplidor = await SuplidorAsync("Distribuidora Detalle");
        var producto = await ProductoAsync("DET-1", costo: 40m);
        var otro = await ProductoAsync("DET-2", costo: 10m);

        var registrada = await Compras(s => s.RegistrarRecepcionAsync(
            Recepcion(suplidor, null, CondicionPago.Contado, new LineaRecepcionDto(producto, 3, 40m), new LineaRecepcionDto(otro, 5, 10m)), CancellationToken.None));

        var recepcion = (await Compras(s => s.ListarRecepcionesAsync(100, CancellationToken.None))).Single(r => r.Id == registrada.Id);

        Assert.Equal(_almacen, recepcion.AlmacenId);
        Assert.Equal(2, recepcion.Lineas.Count);
        var linea = recepcion.Lineas.Single(l => l.ProductoId == producto);
        Assert.Equal((3m, 40m, 120m), (linea.Cantidad, linea.CostoUnitario, linea.Subtotal));
        Assert.Equal(recepcion.Subtotal, recepcion.Lineas.Sum(l => l.Subtotal));
    }

    [Fact]
    public async Task La_orden_y_la_recepcion_se_imprimen_en_pdf_carta_y_termico()
    {
        var suplidor = await SuplidorAsync("Distribuidora PDF");
        var producto = await ProductoAsync("PDF-1", costo: 30m);
        var orden = await Compras(s => s.CrearOrdenAsync(new CrearOrdenDto(suplidor, _almacen, "Entregar en obra", [new LineaOrdenDto(producto, 4, 30m)]), CancellationToken.None));

        foreach (var formato in new[] { FormatoComprobante.Carta, FormatoComprobante.Termico })
        {
            var pdf = await Compras(s => s.ComprobanteOrdenAsync(orden, formato, CancellationToken.None));
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(Assert.IsType<ArchivoDto>(pdf).Contenido, 0, 4));
        }

        var recepcion = await Compras(s => s.RegistrarRecepcionAsync(
            Recepcion(suplidor, orden, CondicionPago.Contado, new LineaRecepcionDto(producto, 4, 30m)), CancellationToken.None));
        foreach (var formato in new[] { FormatoComprobante.Carta, FormatoComprobante.Termico })
        {
            var pdf = await Compras(s => s.ComprobanteRecepcionAsync(recepcion.Id, formato, CancellationToken.None));
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(Assert.IsType<ArchivoDto>(pdf).Contenido, 0, 4));
        }

        // Un id inexistente no da PDF.
        Assert.Null(await Compras(s => s.ComprobanteOrdenAsync(Guid.NewGuid(), FormatoComprobante.Carta, CancellationToken.None)));
    }

    [Fact]
    public async Task La_orden_pendiente_se_edita_y_una_con_recepcion_no()
    {
        var suplidor = await SuplidorAsync("Distribuidora Editar");
        var otro = await SuplidorAsync("Distribuidora Nueva");
        var producto = await ProductoAsync("EDI-1");
        var otroProducto = await ProductoAsync("EDI-2");
        var orden = await Compras(s => s.CrearOrdenAsync(new CrearOrdenDto(suplidor, _almacen, "original", [new LineaOrdenDto(producto, 10, 50m)]), CancellationToken.None));

        await servidor.EjecutarAsync<IComprasService>(s => s.EditarOrdenAsync(
            new EditarOrdenDto(orden, otro, _almacen, "corregida", [new LineaOrdenDto(otroProducto, 4, 25m)]), CancellationToken.None));

        var editada = (await Compras(s => s.ListarOrdenesAsync(true, CancellationToken.None))).Single(o => o.Id == orden);
        Assert.Equal((otro, "corregida", 100m), (editada.SuplidorId, editada.Notas, editada.TotalEsperado));
        Assert.Equal(otroProducto, editada.Lineas.Single().ProductoId);

        // Tras una recepción parcial ya no se puede editar.
        await Compras(s => s.RegistrarRecepcionAsync(Recepcion(otro, orden, CondicionPago.Contado, new LineaRecepcionDto(otroProducto, 2, 25m)), CancellationToken.None));
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IComprasService>(s => s.EditarOrdenAsync(
            new EditarOrdenDto(orden, otro, _almacen, "ya no", [new LineaOrdenDto(producto, 1, 1m)]), CancellationToken.None)));
    }

    [Fact]
    public async Task Una_recepcion_distinta_a_la_orden_solo_entra_autorizada_y_con_motivo()
    {
        var suplidor = await SuplidorAsync("Distribuidora Dos");
        var producto = await ProductoAsync("COMP-2");
        var extra = await ProductoAsync("COMP-2X");
        var orden = await Compras(s => s.CrearOrdenAsync(new CrearOrdenDto(suplidor, _almacen, null, [new LineaOrdenDto(producto, 10, 50m)]), CancellationToken.None));

        var masCantidad = Recepcion(suplidor, orden, CondicionPago.Contado, new LineaRecepcionDto(producto, 12, 50m));
        var error = await Assert.ThrowsAsync<DominioException>(() => Compras(s => s.RegistrarRecepcionAsync(masCantidad, CancellationToken.None)));
        Assert.Contains("difiere", error.Message);
        await Assert.ThrowsAsync<DominioException>(() => Compras(s => s.RegistrarRecepcionAsync(
            Recepcion(suplidor, orden, CondicionPago.Contado, new LineaRecepcionDto(producto, 10, 55m)), CancellationToken.None)));
        await Assert.ThrowsAsync<DominioException>(() => Compras(s => s.RegistrarRecepcionAsync(
            Recepcion(suplidor, orden, CondicionPago.Contado, new LineaRecepcionDto(extra, 1, 50m)), CancellationToken.None)));
        await Assert.ThrowsAsync<DominioException>(() => Compras(s => s.RegistrarRecepcionAsync(masCantidad with { AutorizarDiferencias = true }, CancellationToken.None)));
        Assert.Equal(0m, (await ExistenciaAsync(producto)).Cantidad);

        var autorizada = await Compras(s => s.RegistrarRecepcionAsync(
            masCantidad with { AutorizarDiferencias = true, MotivoDiferencia = "El suplidor envió 2 de regalo" }, CancellationToken.None));

        Assert.NotNull(autorizada.DiferenciaAutorizadaPor);
        Assert.Equal(12m, (await ExistenciaAsync(producto)).Cantidad);
    }

    [Fact]
    public async Task La_compra_a_credito_crea_la_cuenta_por_pagar_y_el_pago_se_aplica_de_la_mas_antigua()
    {
        var suplidor = await SuplidorAsync("Cementos del Norte", diasCredito: 45);
        var producto = await ProductoAsync("COMP-3");

        var r1 = await Compras(s => s.RegistrarRecepcionAsync(Recepcion(suplidor, null, CondicionPago.Credito, new LineaRecepcionDto(producto, 10, 100m)), CancellationToken.None));
        var r2 = await Compras(s => s.RegistrarRecepcionAsync(Recepcion(suplidor, null, CondicionPago.Credito, new LineaRecepcionDto(producto, 5, 100m)), CancellationToken.None));

        var resumen = await Finanzas(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None));
        Assert.Equal(1180m + 590m, resumen.Total);
        Assert.All(resumen.Pendientes, c => Assert.Equal(45, c.DiasParaVencer));
        Assert.Equal(1770m, (await Compras(s => s.ListarSuplidoresAsync("Cementos del Norte", CancellationToken.None))).Single().Saldo);

        await Assert.ThrowsAsync<DominioException>(() => Finanzas(s => s.RegistrarPagoAsync(
            new RegistrarPagoSuplidorDto(suplidor, 500m, MetodoPagoSuplidor.Transferencia, null), CancellationToken.None))); // sin referencia
        await Assert.ThrowsAsync<DominioException>(() => Finanzas(s => s.RegistrarPagoAsync(
            new RegistrarPagoSuplidorDto(suplidor, 2000m, MetodoPagoSuplidor.Efectivo, null), CancellationToken.None))); // más de lo que se debe

        var pago = await Finanzas(s => s.RegistrarPagoAsync(new RegistrarPagoSuplidorDto(suplidor, 1300m, MetodoPagoSuplidor.Cheque, "CK-1001"), CancellationToken.None));

        Assert.StartsWith("PS-", pago.Numero);
        resumen = await Finanzas(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None));
        var restante = Assert.Single(resumen.Pendientes);
        Assert.Equal(470m, restante.Saldo); // la primera (1,180) quedó saldada y la segunda bajó a 470
        Assert.Equal(r2.Ncf, restante.Documento);
        Assert.Contains(resumen.Pagos, p => p.Numero == pago.Numero);
        Assert.NotEqual(r1.Id, r2.Id);

        // El comprobante del pago sale en carta y en térmico; un id inexistente no da PDF.
        foreach (var formato in new[] { FormatoComprobante.Carta, FormatoComprobante.Termico })
        {
            var pdf = Assert.IsType<ArchivoDto>(await Finanzas(s => s.ComprobantePagoAsync(pago.Id, formato, CancellationToken.None)));
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Contenido, 0, 4));
            Assert.Contains(pago.Numero, pdf.Nombre);
        }

        Assert.Null(await Finanzas(s => s.ComprobantePagoAsync(Guid.NewGuid(), FormatoComprobante.Carta, CancellationToken.None)));
    }

    [Fact]
    public async Task Al_suplidor_informal_se_le_emite_el_E41_con_retenciones_y_queda_en_la_cola_fiscal()
    {
        var suplidor = await SuplidorAsync("Juan Bloquero", informal: true, diasCredito: 15);
        var producto = await ProductoAsync("COMP-4");
        var dto = Recepcion(suplidor, null, CondicionPago.Credito, new LineaRecepcionDto(producto, 100, 25m)) with
        {
            Comprobante = ComprobanteCompra.CompraE41, NcfSuplidor = null, PorcentajeIsrRetenido = 10m,
        };

        var recepcion = await Compras(s => s.RegistrarRecepcionAsync(dto, CancellationToken.None));

        Assert.NotNull(recepcion.ENcf);
        Assert.StartsWith("E41", recepcion.ENcf);
        Assert.Equal(2950m, recepcion.Total);
        Assert.Equal(450m + 250m, recepcion.Retenciones); // ITBIS retenido completo + 10 % de ISR
        Assert.Equal(2250m, recepcion.APagar);
        Assert.Equal(2250m, (await Finanzas(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None))).Total);

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var comprobante = await db.ComprobantesFiscales.AsNoTracking().SingleAsync(c => c.ENcf == recepcion.ENcf);
        Assert.Null(comprobante.TerminalId);
        Assert.Equal(TipoComprobanteFiscal.Compras, comprobante.Tipo);
        Assert.Equal(EstadoFiscal.PendienteEnvio, comprobante.Estado);

        var validacion = alcance.ServiceProvider.GetRequiredService<IDocumentosFiscalesServidor>().Validar(comprobante.Xml, null, TipoComprobanteFiscal.Compras);
        Assert.True(validacion.Valido, validacion.Error);
        Assert.Equal(recepcion.ENcf, validacion.ENcf);

        // A un suplidor formal no se le puede emitir E41.
        var formal = await SuplidorAsync("Ferretería Mayorista");
        await Assert.ThrowsAsync<DominioException>(() => Compras(s => s.RegistrarRecepcionAsync(dto with { SuplidorId = formal }, CancellationToken.None)));
    }

    [Fact]
    public async Task El_gasto_menor_emite_E43_y_el_gasto_a_credito_genera_cuenta_por_pagar()
    {
        var categorias = await Finanzas(s => s.ListarCategoriasGastoAsync(CancellationToken.None));
        Assert.True(categorias.Count >= 10); // sembradas por los datos base
        var transporte = categorias.First(c => c.Nombre.Contains("Transporte"));

        var menor = await Finanzas(s => s.RegistrarGastoAsync(new RegistrarGastoDto(
            transporte.Id, "Motoconcho para entrega", "Luis el motoconchista", null, ComprobanteCompra.GastoMenorE43, null, 300m, 0m,
            MetodoPagoGasto.Efectivo, null, null), CancellationToken.None));
        Assert.StartsWith("E43", menor.ENcf);
        await Assert.ThrowsAsync<DominioException>(() => Finanzas(s => s.RegistrarGastoAsync(new RegistrarGastoDto(
            transporte.Id, "Con ITBIS", null, null, ComprobanteCompra.GastoMenorE43, null, 100m, 18m, MetodoPagoGasto.Efectivo, null, null), CancellationToken.None)));

        var suplidor = await SuplidorAsync("Edeeste", tipo: TipoSuplidor.Gastos);
        var luz = categorias.First(c => c.Nombre.Contains("Energía"));
        var credito = await Finanzas(s => s.RegistrarGastoAsync(new RegistrarGastoDto(
            luz.Id, "Factura de luz de octubre", null, null, ComprobanteCompra.DelSuplidor, "E310000000456", 5000m, 900m, MetodoPagoGasto.Credito,
            suplidor, null), CancellationToken.None));

        Assert.Equal("Edeeste", credito.Proveedor);
        var cuenta = Assert.Single((await Finanzas(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None))).Pendientes);
        Assert.Equal(5900m, cuenta.Saldo);
        Assert.Equal(OrigenCuentaPorPagar.Gasto, cuenta.Origen);

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var resumen = await Finanzas(s => s.ResumirGastosAsync(hoy.AddDays(-1), hoy.AddDays(1), CancellationToken.None));
        Assert.Contains(resumen.Gastos, g => g.Id == menor.Id);
        Assert.Contains(resumen.PorCategoria, c => c.Categoria == luz.Nombre && c.Total >= 5900m);
    }

    [Fact]
    public async Task La_salida_de_efectivo_de_una_caja_llega_como_gasto_por_clasificar()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var http = servidor.CreateClient();
        var terminal = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(terminal, codigo, "PC-GASTOS", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(terminal, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);

        var turno = Guid.CreateVersion7();
        var movimiento = Guid.CreateVersion7();
        OperacionSyncRequest[] operaciones =
        [
            new(Guid.CreateVersion7(), 1, TiposOperacion.TurnoAbierto, DateTimeOffset.UtcNow,
                Turno: new TurnoSync(turno, Guid.CreateVersion7(), "cajero", "Cajero", 1000m, DateTimeOffset.UtcNow.AddHours(-1), false, null, null, null, null, [], [])),
            new(Guid.CreateVersion7(), 2, TiposOperacion.MovimientoCaja, DateTimeOffset.UtcNow,
                MovimientoCaja: new MovimientoCajaSync(movimiento, turno, (int)TipoMovimientoCaja.Salida, 236m, "Compra de botellones de agua", "cajero", null, DateTimeOffset.UtcNow)),
            new(Guid.CreateVersion7(), 3, TiposOperacion.MovimientoCaja, DateTimeOffset.UtcNow,
                MovimientoCaja: new MovimientoCajaSync(Guid.CreateVersion7(), turno, (int)TipoMovimientoCaja.Entrada, 500m, "Cambio", "cajero", null, DateTimeOffset.UtcNow)),
        ];
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(operaciones));
        respuesta.EnsureSuccessStatusCode();
        Assert.All((await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados, r => Assert.Equal(EstadosOperacionSync.Procesada, r.Estado));

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var resumen = await Finanzas(s => s.ResumirGastosAsync(hoy, hoy, CancellationToken.None));
        var pendiente = Assert.Single(resumen.Gastos, g => g.PorClasificar && g.NumeroCaja == registro.Numero);
        Assert.Equal(236m, pendiente.Total);
        Assert.Equal(MetodoPagoGasto.EfectivoCaja, pendiente.Metodo);
        Assert.True(resumen.PorClasificar >= 1);

        var agua = (await Finanzas(s => s.ListarCategoriasGastoAsync(CancellationToken.None))).First(c => c.Nombre.Contains("Agua"));
        await Assert.ThrowsAsync<DominioException>(() => Finanzas(s => s.ClasificarGastoAsync(pendiente.Id, new ClasificarGastoDto(
            agua.Id, "Botellones", "Agua Planeta Azul", null, ComprobanteCompra.DelSuplidor, "B0100004567", 236m, 36m), CancellationToken.None))); // no cuadra con lo que salió

        var clasificado = await Finanzas(s => s.ClasificarGastoAsync(pendiente.Id, new ClasificarGastoDto(
            agua.Id, "Botellones", "Agua Planeta Azul", null, ComprobanteCompra.DelSuplidor, "B0100004567", 200m, 36m), CancellationToken.None));

        Assert.False(clasificado.PorClasificar);
        Assert.Equal(agua.Nombre, clasificado.Categoria);
        Assert.Equal(registro.Numero, clasificado.NumeroCaja);
    }
}
