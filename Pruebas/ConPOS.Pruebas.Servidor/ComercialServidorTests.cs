using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Documentos;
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

/// <summary>Fase 10 en el servidor: crédito y cuentas por cobrar, abonos, devoluciones, cotizaciones y conduces.</summary>
public sealed class ComercialServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private Guid _almacen, _und, _detalle;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 30), CancellationToken.None));
        foreach (var tipo in new[] { TipoComprobanteFiscal.Consumo, TipoComprobanteFiscal.CreditoFiscal, TipoComprobanteFiscal.NotaCredito })
        {
            await servidor.AsegurarRangoAsync(tipo);
        }

        _almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.EsPrincipal).Id;
        _und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None))).Single(u => u.Codigo == "UND").Id;
        _detalle = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None))).Single(l => l.EsPredeterminada).Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>Caja registrada con su turno abierto y sus bloques de e-NCF.</summary>
    private sealed class CajaPrueba
    {
        public required HttpClient Http { get; init; }
        public required Guid TerminalId { get; init; }
        public required int Numero { get; init; }
        public Guid Turno { get; } = Guid.CreateVersion7();
        public Dictionary<TipoComprobanteFiscal, long> Proximo { get; } = [];
        public long Secuencia { get; set; } = 1;
        public long NumeroVenta { get; set; }

        public string ENcf(TipoComprobanteFiscal tipo) => NumeroENcf.Formatear(tipo, Proximo[tipo]++);
    }

    private async Task<CajaPrueba> CajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-COMERCIAL", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);

        var caja = new CajaPrueba { Http = http, TerminalId = id, Numero = registro.Numero };
        foreach (var tipo in new[] { TipoComprobanteFiscal.Consumo, TipoComprobanteFiscal.CreditoFiscal, TipoComprobanteFiscal.NotaCredito })
        {
            var r = await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), (int)tipo, 0)))
                .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>();
            caja.Proximo[tipo] = r!.Asignacion!.Desde;
        }

        Assert.All(await EnviarAsync(caja, new OperacionSyncRequest(Guid.CreateVersion7(), 0, TiposOperacion.TurnoAbierto, DateTimeOffset.UtcNow,
            Turno: new TurnoSync(caja.Turno, Guid.CreateVersion7(), "cajero", "Cajero", 0m, DateTimeOffset.UtcNow.AddHours(-1), false, null, null, null, null, [], []))),
            r => Assert.Equal(EstadosOperacionSync.Procesada, r.Estado));
        return caja;
    }

    private static async Task<IReadOnlyList<ResultadoOperacionSync>> EnviarAsync(CajaPrueba caja, params OperacionSyncRequest[] operaciones)
    {
        var numeradas = operaciones.Select(o => o with { Secuencia = caja.Secuencia++ }).ToArray();
        var respuesta = await caja.Http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(numeradas));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados;
    }

    private async Task<Guid> ProductoAsync(string codigo, decimal existencia = 50)
    {
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, _und, TasaItbis.General, 0, [], [new PrecioDto(_detalle, 0, 118m, null)]), CancellationToken.None));
        await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, _almacen, TipoMovimiento.Compra, existencia, 60m, "Compra", null, DateTimeOffset.UtcNow), CancellationToken.None));
        return producto;
    }

    private Task<Guid> ClienteAsync(string nombre, string documento, decimal limite = 10_000m) =>
        servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
            nombre, documento, null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, true, limite, 30), CancellationToken.None));

    /// <summary>Venta de <paramref name="cantidad"/> × 118 (con ITBIS) a crédito o de contado.</summary>
    private OperacionSyncRequest Venta(CajaPrueba caja, Guid producto, decimal cantidad, Guid? clienteId, bool credito, out VentaSync venta, Guid? cotizacionId = null)
    {
        var total = 118m * cantidad;
        var tipo = clienteId is null ? TipoComprobanteFiscal.Consumo : TipoComprobanteFiscal.CreditoFiscal;
        venta = new VentaSync(Guid.CreateVersion7(), caja.Turno, ++caja.NumeroVenta, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajero",
            clienteId is null ? "Consumidor final" : "Cliente", clienteId is null ? null : "131922058", (int)tipo,
            [new LineaVentaSync(Guid.CreateVersion7(), producto, "COD", "Producto", _und, "UND", cantidad, cantidad, 118m, total, 0, 18, null, null)],
            [new PagoVentaSync(credito ? (int)MetodoPago.Credito : (int)MetodoPago.Efectivo, total, null)],
            total, caja.ENcf(tipo), clienteId, credito ? 30 : 0, cotizacionId);
        return new OperacionSyncRequest(Guid.CreateVersion7(), 0, TiposOperacion.Venta, DateTimeOffset.UtcNow, Venta: venta);
    }

    private Task<ClienteDto?> ClienteDtoAsync(Guid id) => servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(id, CancellationToken.None));

    private async Task<decimal> ExistenciaAsync(Guid producto)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == _almacen).Select(e => e.Cantidad).SingleAsync();
    }

    [Fact]
    public async Task La_venta_a_credito_crea_la_cuenta_y_el_abono_aplica_con_saldo_a_favor()
    {
        var caja = await CajaAsync();
        var producto = await ProductoAsync("CXC-1");
        var cliente = await ClienteAsync("Constructora Abonos", "131000001");

        Assert.All(await EnviarAsync(caja, Venta(caja, producto, 10, cliente, true, out var venta1), Venta(caja, producto, 5, cliente, true, out var venta2)),
            r => Assert.Equal(EstadosOperacionSync.Procesada, r.Estado));
        Assert.Equal(1770m, (await ClienteDtoAsync(cliente))!.Saldo);

        // La caja recibe el saldo y las cuentas con la sincronización.
        var clientes = await caja.Http.GetFromJsonAsync<CambiosResponse<ClienteSync>>($"{RutasApi.Cambios}/{EntidadesSincronizadas.Clientes}?desde=0");
        Assert.Contains(clientes!.Elementos, c => c.Id == cliente && c.Saldo == 1770m && c.LimiteCredito == 10_000m);
        var cuentas = await caja.Http.GetFromJsonAsync<CambiosResponse<CuentaCobrarSync>>($"{RutasApi.Cambios}/{EntidadesSincronizadas.CuentasCobrar}?desde=0");
        Assert.Equal(2, cuentas!.Elementos.Count(c => c.ClienteId == cliente));

        // Abono de 2,000 propuesto a la segunda factura: cubre las dos y sobran 230 a favor.
        var abono = new AbonoSync(Guid.CreateVersion7(), caja.Turno, 1, DateTimeOffset.UtcNow, cliente, "Constructora Abonos", 2000m, (int)MetodoPago.Efectivo,
            null, "cajero", [new AplicacionAbonoSync(venta2.Id, 590m)]);
        Assert.Equal(EstadosOperacionSync.Procesada, Assert.Single(await EnviarAsync(caja, new OperacionSyncRequest(Guid.CreateVersion7(), 0, TiposOperacion.Abono, DateTimeOffset.UtcNow, Abono: abono))).Estado);
        var despues = (await ClienteDtoAsync(cliente))!;
        Assert.Equal((0m, 230m), (despues.Saldo, despues.SaldoAFavor));

        // La próxima factura a crédito consume el saldo a favor.
        await EnviarAsync(caja, Venta(caja, producto, 5, cliente, true, out _));
        var final = (await ClienteDtoAsync(cliente))!;
        Assert.Equal((360m, 0m), (final.Saldo, final.SaldoAFavor));

        var estado = await servidor.EjecutarAsync<IClienteService, EstadoCuentaDto?>(s => s.ObtenerEstadoCuentaAsync(cliente, CancellationToken.None));
        Assert.Equal((360m, 360m), (estado!.Antiguedad.PorVencer, estado.Pendientes.Single().Saldo));
        Assert.Equal(230m, Assert.Single(estado.Abonos).SinAplicar);
        Assert.Contains((await servidor.EjecutarAsync<IClienteService, ResumenCuentasCobrarDto>(s => s.ResumirCuentasCobrarAsync(CancellationToken.None))).PorCliente,
            c => c.ClienteId == cliente && c.Antiguedad.Total == 360m);
    }

    [Fact]
    public async Task La_devolucion_respeta_lo_vendido_reingresa_inventario_y_rebaja_el_credito()
    {
        var caja = await CajaAsync();
        var producto = await ProductoAsync("DEV-1");
        var cliente = await ClienteAsync("Constructora Devoluciones", "131000002");
        await EnviarAsync(caja, Venta(caja, producto, 10, cliente, true, out var venta));
        Assert.Equal(40m, await ExistenciaAsync(producto));

        // Otra caja consulta la venta por su e-NCF (lo hace para una devolución).
        var otra = await CajaAsync();
        var consulta = await otra.Http.GetFromJsonAsync<VentaDevolucionResponse>($"{RutasApi.VentaPorENcf}/{venta.ENcf}");
        Assert.Equal((venta.Id, 0), (consulta!.Venta.Id, consulta.Devuelto.Count));
        Assert.Equal(HttpStatusCode.NotFound, (await otra.Http.GetAsync($"{RutasApi.VentaPorENcf}/E319999999999")).StatusCode);

        OperacionSyncRequest Devolver(CajaPrueba desde, decimal cantidad, decimal total, string? encf = null) => new(Guid.CreateVersion7(), 0, TiposOperacion.Devolucion, DateTimeOffset.UtcNow,
            Devolucion: new DevolucionSync(Guid.CreateVersion7(), desde.Turno, desde.Secuencia, DateTimeOffset.UtcNow, "cajero", "supervisor", "Defecto", venta.Id,
                (int)FormaReembolso.RebajaCredito, encf ?? desde.ENcf(TipoComprobanteFiscal.NotaCredito), [new LineaDevolucionSync(venta.Lineas[0].Id, cantidad)], total));

        // La otra caja devuelve 4 (472): vuelve al inventario y baja la cuenta por cobrar.
        Assert.Equal(EstadosOperacionSync.Procesada, Assert.Single(await EnviarAsync(otra, Devolver(otra, 4, 472m))).Estado);
        Assert.Equal(44m, await ExistenciaAsync(producto));
        Assert.Equal(708m, (await ClienteDtoAsync(cliente))!.Saldo);
        consulta = await otra.Http.GetFromJsonAsync<VentaDevolucionResponse>($"{RutasApi.VentaPorENcf}/{venta.ENcf}");
        Assert.Equal(4m, Assert.Single(consulta!.Devuelto).Cantidad);

        // Más de lo que queda (6), o con un e-NCF que no es de la caja: rechazadas sin tocar nada.
        var exceso = Assert.Single(await EnviarAsync(caja, Devolver(caja, 7, 826m)));
        Assert.Contains("como máximo 6", exceso.Error);
        var ajeno = Assert.Single(await EnviarAsync(caja, Devolver(caja, 1, 118m, NumeroENcf.Formatear(TipoComprobanteFiscal.NotaCredito, otra.Proximo[TipoComprobanteFiscal.NotaCredito]))));
        Assert.Contains("no pertenece", ajeno.Error);
        Assert.Equal(44m, await ExistenciaAsync(producto));

        var listadas = await servidor.EjecutarAsync<IVentaService, IReadOnlyList<DevolucionResumenDto>>(s => s.ListarDevolucionesAsync(50, CancellationToken.None));
        Assert.Contains(listadas, d => d.ENcfOriginal == venta.ENcf && d.Total == 472m && d.FormaReembolso == FormaReembolso.RebajaCredito);
    }

    [Fact]
    public async Task La_cotizacion_de_una_caja_se_consulta_desde_otra_y_se_marca_facturada()
    {
        var cajaA = await CajaAsync();
        var cajaB = await CajaAsync();
        var producto = await ProductoAsync("COT-1");
        var cotizacion = new CotizacionSync(Guid.CreateVersion7(), 1, DateTimeOffset.UtcNow, 15, "cajero", null, "Juan Pérez", null, 32,
            [new LineaVentaSync(Guid.CreateVersion7(), producto, "COT-1", "Producto", _und, "UND", 3, 3, 118m, 354m, 0, 18, null, null)], 354m, "0103");
        Assert.Equal(EstadosOperacionSync.Procesada, Assert.Single(await EnviarAsync(cajaA,
            new OperacionSyncRequest(Guid.CreateVersion7(), 0, TiposOperacion.Cotizacion, DateTimeOffset.UtcNow, Cotizacion: cotizacion))).Estado);

        // Formato nuevo (COT-{códigoSucursalYCaja}-...): se consulta por el código, no por el nº interno de caja.
        var consulta = await cajaB.Http.GetFromJsonAsync<CotizacionConsultaResponse>($"{RutasApi.CotizacionPorNumero}/COT-0103-000001");
        Assert.Equal((cotizacion.Id, 354m, (int)EstadoCotizacion.Vigente), (consulta!.Cotizacion.Id, consulta.Cotizacion.Total, consulta.Estado));
        Assert.Equal(HttpStatusCode.NotFound, (await cajaB.Http.GetAsync($"{RutasApi.CotizacionPorNumero}/COT-0103-000099")).StatusCode);
        // El formato anterior (COT-C{nºcaja}-...) sigue funcionando.
        var consultaVieja = await cajaB.Http.GetFromJsonAsync<CotizacionConsultaResponse>($"{RutasApi.CotizacionPorNumero}/COT-C{cajaA.Numero}-000001");
        Assert.Equal(cotizacion.Id, consultaVieja!.Cotizacion.Id);

        await EnviarAsync(cajaB, Venta(cajaB, producto, 3, null, false, out _, cotizacion.Id));
        var cotizaciones = await servidor.EjecutarAsync<IVentaService, IReadOnlyList<CotizacionResumenDto>>(s => s.ListarCotizacionesAsync(50, CancellationToken.None));
        Assert.Equal(EstadoCotizacion.Facturada, cotizaciones.Single(c => c.Id == cotizacion.Id).Estado);
    }

    [Fact]
    public async Task El_conduce_llega_con_la_venta_y_el_almacen_lo_entrega_por_partes()
    {
        var caja = await CajaAsync();
        var producto = await ProductoAsync("CON-1");
        var ventaOp = Venta(caja, producto, 20, null, false, out var venta);
        var conduce = new ConduceSync(Guid.CreateVersion7(), venta.Id, (int)DestinoConduce.Domicilio, "Calle 5 #12", "Ana", null,
            [new LineaConduceSync(venta.Lineas[0].Id, 20)]);
        Assert.All(await EnviarAsync(caja, ventaOp, new OperacionSyncRequest(Guid.CreateVersion7(), 0, TiposOperacion.Conduce, DateTimeOffset.UtcNow, Conduce: conduce)),
            r => Assert.Equal(EstadosOperacionSync.Procesada, r.Estado));

        var pendiente = (await servidor.EjecutarAsync<IDespachoService, IReadOnlyList<ConduceDto>>(s => s.ListarAsync(true, CancellationToken.None))).Single(c => c.Id == conduce.Id);
        // Una caja que aún no manda el número del conduce recibe el siguiente de su caja; la venta queda a la vista.
        Assert.Matches(@"^CD-(\d+-)?000001$", pendiente.Numero);
        Assert.StartsWith("FAC-", pendiente.NumeroVenta);
        var linea = pendiente.Lineas.Single();
        Assert.Equal(TipoMovimientoConduce.Creado, pendiente.Movimientos!.Single().Tipo);   // la línea de tiempo empieza en la caja

        // Despachado: sale el comprobante para firmar (con espacios en blanco para nombre y cédula).
        var despachado = await servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.DespacharAsync(conduce.Id, new Dictionary<Guid, decimal> { [linea.Id] = 20 }, CancellationToken.None));
        Assert.Equal(EstadoConduce.Despachado, despachado.Estado);
        var paraFirmar = await servidor.EjecutarAsync<IDespachoService, ArchivoDto?>(s => s.ComprobanteEntregaAsync(conduce.Id, 0, FormatoComprobante.Carta, CancellationToken.None));
        Assert.Contains("(Para firmar) Tj", System.Text.Encoding.Latin1.GetString(paraFirmar!.Contenido));

        // No se entregó: vuelve a pendiente con el motivo y se cuenta el intento.
        var devuelto = await servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.VolverAPendienteAsync(conduce.Id, "Cliente ausente", CancellationToken.None));
        Assert.Equal((EstadoConduce.Pendiente, 1), (devuelto.Estado, devuelto.IntentosFallidos));
        Assert.Equal((TipoMovimientoConduce.VueltaAPendiente, "Cliente ausente"), (devuelto.Movimientos![0].Tipo, devuelto.Movimientos[0].Detalle));   // lo más reciente primero

        await servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.DespacharAsync(conduce.Id, new Dictionary<Guid, decimal> { [linea.Id] = 12 }, CancellationToken.None));
        var parcial = await servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.RegistrarEntregaAsync(conduce.Id,
            new RegistrarEntregaDto("Ana", "001-1234567-8", new Dictionary<Guid, decimal> { [linea.Id] = 12 }), CancellationToken.None));
        Assert.Equal((EstadoConduce.Pendiente, 8m), (parcial.Estado, parcial.Lineas.Single().Pendiente));
        Assert.Equal((1, "001-1234567-8"), (parcial.Entregas.Single().Secuencia, parcial.Entregas.Single().Cedula));

        // El comprobante de entrega se genera en ambos formatos (lo firma el cliente).
        var carta = await servidor.EjecutarAsync<IDespachoService, ArchivoDto?>(s => s.ComprobanteEntregaAsync(conduce.Id, 1, FormatoComprobante.Carta, CancellationToken.None));
        var termico = await servidor.EjecutarAsync<IDespachoService, ArchivoDto?>(s => s.ComprobanteEntregaAsync(conduce.Id, 1, FormatoComprobante.Termico, CancellationToken.None));
        Assert.NotNull(carta);
        Assert.NotNull(termico);
        Assert.StartsWith("%PDF", System.Text.Encoding.Latin1.GetString(carta!.Contenido, 0, 4));
        Assert.StartsWith("%PDF", System.Text.Encoding.Latin1.GetString(termico!.Contenido, 0, 4));
        Assert.Null(await servidor.EjecutarAsync<IDespachoService, ArchivoDto?>(s => s.ComprobanteEntregaAsync(conduce.Id, 99, FormatoComprobante.Carta, CancellationToken.None)));

        // La observación es una nota interna: no sale impresa.
        await servidor.EjecutarAsync<IComentarioDocumentoService>(s => s.GuardarAsync(TipoDocumento.EntregaConduce, conduce.Id, 1, "Entregado en obra", CancellationToken.None));
        var conNota = await servidor.EjecutarAsync<IDespachoService, ArchivoDto?>(s => s.ComprobanteEntregaAsync(conduce.Id, 1, FormatoComprobante.Carta, CancellationToken.None));
        Assert.DoesNotContain("Entregado en obra", System.Text.Encoding.Latin1.GetString(conNota!.Contenido));

        // Sin despachar de nuevo no se cierra.
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.RegistrarEntregaAsync(conduce.Id,
            new RegistrarEntregaDto("Pedro", "002-7654321-0", new Dictionary<Guid, decimal> { [linea.Id] = 8 }), CancellationToken.None)));
        await servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.DespacharAsync(conduce.Id, new Dictionary<Guid, decimal> { [linea.Id] = 8 }, CancellationToken.None));
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.RegistrarEntregaAsync(conduce.Id,
            new RegistrarEntregaDto("Ana", "001-1234567-8", new Dictionary<Guid, decimal> { [linea.Id] = 9 }), CancellationToken.None)));
        var cerrado = await servidor.EjecutarAsync<IDespachoService, ConduceDto>(s => s.RegistrarEntregaAsync(conduce.Id,
            new RegistrarEntregaDto("Pedro", "002-7654321-0", new Dictionary<Guid, decimal> { [linea.Id] = 8 }), CancellationToken.None));
        Assert.Equal((EstadoConduce.Cerrado, 2), (cerrado.Estado, cerrado.Entregas.Count));
        Assert.Equal([1, 2], cerrado.Entregas.Select(e => e.Secuencia));
        Assert.DoesNotContain(await servidor.EjecutarAsync<IDespachoService, IReadOnlyList<ConduceDto>>(s => s.ListarAsync(true, CancellationToken.None)), c => c.Id == conduce.Id);
    }

    [Fact]
    public async Task No_se_repite_el_documento_de_un_cliente()
    {
        await ClienteAsync("Ferretería Uno", "131000009");
        var error = await Assert.ThrowsAsync<DominioException>(() => ClienteAsync("Ferretería Repetida", "131-00000-9"));
        Assert.Contains("Ya existe un cliente", error.Message);
    }
}
