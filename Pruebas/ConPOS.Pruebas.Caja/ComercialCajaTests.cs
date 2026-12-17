using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

/// <summary>Fase 10 en la caja (SQLite real, sin servidor): crédito, abonos, cotizaciones, devoluciones y conduces.</summary>
public sealed class ComercialCajaTests : IAsyncLifetime
{
    private const string Clave = "Clave12345";
    private const string Pin = "4321";
    private static readonly Guid Almacen = Guid.CreateVersion7();
    private static readonly DateOnly Vence = DateOnly.FromDateTime(DateTime.Today.AddYears(1));

    private readonly TermicaFalsa _termica = new();
    private CajaPruebas _caja = null!;
    private Unidad _und = null!;
    private ListaPrecio _mayorista = null!;
    private Producto _cemento = null!, _clavo = null!;
    private Cliente _constructora = null!, _contado = null!;

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync(s => CajaPruebas.Reemplazar<IImpresoraTermica>(s, _termica));

        _und = new Unidad("UND", "Unidad", false);
        var detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        _mayorista = new ListaPrecio("Mayorista", esPredeterminada: false);
        var categoria = Guid.CreateVersion7();
        _cemento = new Producto("CEM-425", null, "Cemento gris 42.5 kg", null, categoria, null, _und.Id, TasaItbis.General, 0);
        _cemento.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 500m, null), new DatosPrecio(_mayorista.Id, 0, 450m, null)], detalle.Id);
        _clavo = new Producto("CLV-3", null, "Clavo corriente 3\"", null, categoria, null, _und.Id, TasaItbis.General, 0);
        _clavo.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 10m, null)], detalle.Id);

        _constructora = Cliente.Replicar(Guid.CreateVersion7(), "Constructora Díaz SRL", "131922058", null, null, null, TipoComprobanteFiscal.CreditoFiscal,
            _mayorista.Id, true, creditoHabilitado: true, limite: 3000m, dias: 30, saldo: 0, saldoAFavor: 0, version: 1, eliminado: false);
        _contado = Cliente.Replicar(Guid.CreateVersion7(), "Juan Contado", "00112345678", null, null, null, TipoComprobanteFiscal.Consumo,
            null, true, creditoHabilitado: false, limite: 0, dias: 0, saldo: 0, saldoAFavor: 0, version: 2, eliminado: false);

        var roles = Rol.CrearRolesIniciales();
        var cajero = new Usuario("cajero", "Juan Pérez", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Cajero).Id);
        var supervisor = new Usuario("supervisor", "María Díaz", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Supervisor).Id);
        supervisor.EstablecerPin(HasherContrasena.Hash(Pin));

        await using var db = await DbAsync();
        db.Configuracion.Add(new ConfiguracionLocal
        {
            TerminalId = Guid.CreateVersion7(), NumeroCaja = 2, EmpresaNombre = "Ferretería X", EmpresaRnc = "101000001",
            SucursalNombre = "Centro", AlmacenId = Almacen, SecretoProtegido = [1],
        });
        db.AddRange(_und, detalle, _mayorista, _cemento, _clavo, _constructora, _contado);
        db.Roles.AddRange(roles);
        db.Usuarios.AddRange(cajero, supervisor);
        db.SecuenciasNcf.AddRange(
            new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 1, Hasta = 100, Siguiente = 1, Vencimiento = Vence },
            new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.CreditoFiscal, Desde = 1, Hasta = 100, Siguiente = 1, Vencimiento = Vence },
            new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.NotaCredito, Desde = 1, Hasta = 2, Siguiente = 1, Vencimiento = Vence });
        await db.SaveChangesAsync();

        await _caja.Obtener<IParametrosLocales>().GuardarAsync(
            ParametrosCajaDto.Predeterminados with { FormatoPredeterminado = FormatoImpresion.Termica80, ImpresoraTermica = "Termica" }, CancellationToken.None);
        Assert.True((await _caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync("cajero", Clave, CancellationToken.None)).Exitoso);
        Assert.True((await _caja.Obtener<ITurnoService>().AbrirAsync(1000m, CancellationToken.None)).Exitoso);
    }

    public async Task DisposeAsync() => await _caja.DisposeAsync();

    private Task<CajaDbContext> DbAsync() => _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();

    private IVentaEnCurso Venta => _caja.Obtener<IVentaEnCurso>();
    private IPuntoVentaService PuntoVenta => _caja.Obtener<IPuntoVentaService>();
    private IClientesLocales Clientes => _caja.Obtener<IClientesLocales>();

    private async Task AgregarAsync(string codigo, decimal cantidad)
    {
        var producto = (await _caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
        Assert.True((await Venta.AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
    }

    private async Task ElegirAsync(Cliente cliente) =>
        Assert.True((await Venta.EstablecerClienteRegistradoAsync((await Clientes.ObtenerAsync(cliente.Id, CancellationToken.None))!, cliente.TipoComprobante, CancellationToken.None)).Exitoso);

    private Task<Resultado<VentaRegistradaDto>> CobrarAsync(OpcionesCobro? opciones = null, params DatosPago[] pagos) =>
        PuntoVenta.CobrarAsync(pagos, FormatoImpresion.Termica80, opciones ?? new OpcionesCobro(), CancellationToken.None);

    private async Task<IReadOnlyList<OperacionSyncRequest>> PendientesAsync() =>
        await _caja.Obtener<IAlmacenSincronizacion>().ObtenerPendientesAsync(100, CancellationToken.None);

    [Fact]
    public async Task La_venta_a_credito_respeta_el_limite_y_el_supervisor_puede_autorizar_el_exceso()
    {
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 4);   // lista mayorista: 4 × 450 = 1,800
        Assert.Equal(1800m, Venta.Totales.Total);

        var primera = await CobrarAsync(null, new DatosPago(MetodoPago.Credito, 1800m, null));
        Assert.True(primera.Exitoso, primera.Error);

        await using (var db = await DbAsync())
        {
            var venta = await db.Ventas.SingleAsync();
            Assert.Equal((_constructora.Id, 1800m, HoraHoy().AddDays(30)), (venta.ClienteId, venta.MontoCredito, venta.FechaLimitePago));
        }

        Assert.Equal(1800m, (await Clientes.ObtenerAsync(_constructora.Id, CancellationToken.None))!.SaldoConocido);   // aún sin servidor
        var operacion = Assert.Single(await PendientesAsync(), o => o.Tipo == OperacionPendiente.Venta);
        Assert.Equal((_constructora.Id, 30), (operacion.Venta!.ClienteId, operacion.Venta.DiasCredito));

        // La segunda supera el límite (1,800 + 1,350 > 3,000): sin PIN no se cobra; con PIN sí.
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 3);
        Assert.Contains("supera el límite", await PuntoVenta.MotivoAutorizacionCreditoAsync(1350m, CancellationToken.None));
        var sinPin = await CobrarAsync(null, new DatosPago(MetodoPago.Credito, 1350m, null));
        Assert.False(sinPin.Exitoso);
        Assert.False(Venta.EstaVacia);
        Assert.True((await CobrarAsync(new OpcionesCobro(Pin), new DatosPago(MetodoPago.Credito, 1350m, null))).Exitoso);
        Assert.Equal(3150m, (await Clientes.ObtenerAsync(_constructora.Id, CancellationToken.None))!.SaldoConocido);
    }

    [Fact]
    public async Task Sin_cliente_registrado_o_sin_credito_habilitado_no_se_vende_a_credito_sin_supervisor()
    {
        await AgregarAsync("CLV-3", 10);
        Assert.Contains("cliente registrado", (await CobrarAsync(null, new DatosPago(MetodoPago.Credito, 100m, null))).Error);

        await ElegirAsync(_contado);
        Assert.Contains("no tiene crédito habilitado", await PuntoVenta.MotivoAutorizacionCreditoAsync(100m, CancellationToken.None));
        Assert.False((await CobrarAsync(new OpcionesCobro("9999"), new DatosPago(MetodoPago.Credito, 100m, null))).Exitoso);
        Assert.True((await CobrarAsync(new OpcionesCobro(Pin), new DatosPago(MetodoPago.Credito, 100m, null))).Exitoso);
    }

    [Fact]
    public async Task Sin_conexion_el_credito_por_encima_del_tope_necesita_supervisor()
    {
        var parametros = _caja.Obtener<IParametrosLocales>();
        await parametros.GuardarAsync((await parametros.ObtenerAsync(CancellationToken.None)) with { TopeCreditoSinConexion = 1000m }, CancellationToken.None);
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 3);   // 1,350: dentro del límite, pero sin servidor supera el tope

        Assert.Contains("sin conexión", await PuntoVenta.MotivoAutorizacionCreditoAsync(1350m, CancellationToken.None));
        Assert.Null(await PuntoVenta.MotivoAutorizacionCreditoAsync(900m, CancellationToken.None));
    }

    [Fact]
    public async Task La_lista_de_precios_del_cliente_se_aplica_y_se_quita_al_cambiar_de_cliente()
    {
        await AgregarAsync("CEM-425", 2);
        Assert.Equal(1000m, Venta.Totales.Total);

        await ElegirAsync(_constructora);
        Assert.Equal(900m, Venta.Totales.Total);

        Assert.True(Venta.EstablecerCliente("Otro", null, TipoComprobanteFiscal.Consumo).Exitoso);
        Assert.Equal(1000m, Venta.Totales.Total);
    }

    [Fact]
    public async Task El_abono_se_aplica_a_las_facturas_mas_antiguas_y_suma_al_efectivo_del_cierre()
    {
        // Una factura que ya está en el servidor (300) y una venta a crédito de hoy sin sincronizar (900).
        await using (var db = await DbAsync())
        {
            db.CuentasCobrar.Add(CuentaPorCobrar.Replicar(Guid.CreateVersion7(), _constructora.Id, "C1-000007", "E310000000900", DateTimeOffset.UtcNow.AddDays(-40),
                HoraHoy().AddDays(-10), 500m, 300m, EstadoCuentaPorCobrar.Pendiente, 5, false));
            await db.SaveChangesAsync();
            await db.Clientes.Where(c => c.Id == _constructora.Id).ExecuteUpdateAsync(u => u.SetProperty(c => c.Saldo, 300m));
        }

        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 2);
        Assert.True((await CobrarAsync(null, new DatosPago(MetodoPago.Credito, 900m, null))).Exitoso);
        Assert.Equal(1200m, (await Clientes.ObtenerAsync(_constructora.Id, CancellationToken.None))!.SaldoConocido);

        var abono = await _caja.Obtener<ICobrosService>().RegistrarAbonoAsync(_constructora.Id, 500m, MetodoPago.Efectivo, null, FormatoImpresion.Termica80, CancellationToken.None);

        Assert.True(abono.Exitoso, abono.Error);
        Assert.Equal(700m, abono.Valor!.SaldoRestante);
        var cuentas = await Clientes.CuentasPendientesAsync(_constructora.Id, CancellationToken.None);
        Assert.Equal([700m], cuentas.Select(c => c.Saldo));          // la vieja quedó saldada; de la nueva quedan 700
        Assert.True(cuentas[0].PendienteDeSincronizar);
        Assert.Contains("RECIBO DE INGRESO", _termica.Tickets.Last().ComoTexto());

        var operacion = Assert.Single(await PendientesAsync(), o => o.Tipo == OperacionPendiente.Abono);
        Assert.Equal([200m, 300m], operacion.Abono!.Aplicaciones.Select(a => a.Monto).Order());

        var turno = (await _caja.Obtener<IPosLocal>().ObtenerTurnoAbiertoAsync(CancellationToken.None))!;
        var cuadre = await _caja.Obtener<IPosLocal>().CalcularCuadreAsync(turno, CancellationToken.None);
        Assert.Equal((500m, 1, 1500m), (cuadre.AbonosEfectivo, cuadre.CantidadAbonos, cuadre.EfectivoEsperado));
    }

    [Fact]
    public async Task El_abono_con_tarjeta_suma_al_esperado_de_tarjeta_del_cierre()
    {
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 2);
        Assert.True((await CobrarAsync(null, new DatosPago(MetodoPago.Credito, 900m, null))).Exitoso);

        var sinAprobacion = await _caja.Obtener<ICobrosService>().RegistrarAbonoAsync(_constructora.Id, 400m, MetodoPago.Tarjeta, null, FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.Contains("aprobación", sinAprobacion.Error);

        var abono = await _caja.Obtener<ICobrosService>().RegistrarAbonoAsync(_constructora.Id, 400m, MetodoPago.Tarjeta, "APR-9", FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(abono.Exitoso, abono.Error);

        var cierre = await _caja.Obtener<ITurnoService>().CerrarAsync([], 1000m,
            new Dictionary<MetodoPago, decimal> { [MetodoPago.Tarjeta] = 400m }, CancellationToken.None);
        Assert.True(cierre.Exitoso, cierre.Error);

        await using var db = await DbAsync();
        var turno = await db.Turnos.Include(t => t.CuadreMetodos).SingleAsync();
        var tarjeta = turno.CuadreMetodos.Single(m => m.Metodo == MetodoPago.Tarjeta);
        Assert.Equal((400m, 400m), (tarjeta.Esperado, tarjeta.Declarado));   // antes: esperado 0, salía como sobrante
        Assert.Equal(1000m, turno.CuadreMetodos.Single(m => m.Metodo == MetodoPago.Efectivo).Esperado);
    }

    [Fact]
    public async Task La_cotizacion_guarda_el_precio_y_al_facturarla_se_puede_respetar()
    {
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 10);   // 4,500 con la lista mayorista
        var cotizaciones = _caja.Obtener<ICotizacionService>();

        var cotizada = await cotizaciones.CrearDesdeVentaAsync(FormatoImpresion.Termica80, CancellationToken.None);

        Assert.True(cotizada.Exitoso, cotizada.Error);
        Assert.Equal(("COT-C2-000001", 4500m), (cotizada.Valor!.Numero, cotizada.Valor.Total));
        Assert.True(Venta.EstaVacia);
        Assert.Contains("COTIZACIÓN", _termica.Tickets.Last().ComoTexto());
        Assert.Single(await PendientesAsync(), o => o.Tipo == OperacionPendiente.Cotizacion);
        await using (var db = await DbAsync())
        {
            Assert.Equal(0, await db.MovimientosInventario.CountAsync());   // no mueve inventario
        }

        // Sube el precio mayorista: la cotización avisa y se puede respetar el precio cotizado.
        await using (var db = await DbAsync())
        {
            await db.PreciosProducto.Where(p => p.ListaPrecioId == _mayorista.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.Precio, 480m));
        }

        var encontrada = await cotizaciones.BuscarAsync("1", CancellationToken.None);
        Assert.True(encontrada.Exitoso, encontrada.Error);
        Assert.True(encontrada.Valor!.PreciosCambiaron);
        Assert.Equal(4800m, encontrada.Valor.TotalActual);

        Assert.True((await cotizaciones.CargarEnVentaAsync(encontrada.Valor, usarPreciosCotizados: true, CancellationToken.None)).Exitoso);
        Assert.Equal(4500m, Venta.Totales.Total);
        Assert.Equal(_constructora.Id, Venta.ClienteRegistrado?.Id);
        Assert.True((await CobrarAsync(new OpcionesCobro(Pin), new DatosPago(MetodoPago.Efectivo, 4500m, null))).Exitoso);

        await using var lectura = await DbAsync();
        var venta = await lectura.Ventas.SingleAsync();
        Assert.Equal(cotizada.Valor.Id, venta.CotizacionId);
        Assert.Equal(EstadoCotizacion.Facturada, (await lectura.Cotizaciones.SingleAsync()).Estado);
        Assert.False((await cotizaciones.CargarEnVentaAsync(encontrada.Valor with { Estado = EstadoCotizacion.Facturada }, true, CancellationToken.None)).Exitoso);
    }

    [Fact]
    public async Task La_devolucion_emite_nota_de_credito_reingresa_inventario_y_no_entrega_dinero()
    {
        await AgregarAsync("CLV-3", 10);
        var venta = await CobrarAsync(null, new DatosPago(MetodoPago.Efectivo, 100m, null));
        Assert.True(venta.Exitoso, venta.Error);
        var devoluciones = _caja.Obtener<IDevolucionService>();

        var encontrada = await devoluciones.BuscarVentaAsync(venta.Valor!.Numero, CancellationToken.None);
        Assert.True(encontrada.Exitoso, encontrada.Error);
        var linea = Assert.Single(encontrada.Valor!.Lineas);

        // Sin PIN no se puede; con PIN se devuelven 4.
        Assert.False((await devoluciones.RegistrarAsync(encontrada.Valor, [new DatosLineaDevolucion(linea.LineaVentaId, 4)], "Sobrante",
            null, FormatoImpresion.Termica80, CancellationToken.None)).Exitoso);
        var devolucion = await devoluciones.RegistrarAsync(encontrada.Valor, [new DatosLineaDevolucion(linea.LineaVentaId, 4)], "Sobrante de obra",
            Pin, FormatoImpresion.Termica80, CancellationToken.None);

        Assert.True(devolucion.Exitoso, devolucion.Error);
        Assert.Equal(("E340000000001", 40m), (devolucion.Valor!.ENcf, devolucion.Valor.Total));
        Assert.Contains("NOTA DE CRÉDITO", _termica.Tickets.Last().ComoTexto());
        var existencia = await _caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(_clavo.Id, CancellationToken.None);
        Assert.Equal(-6m, existencia.CantidadEstimada);   // salieron 10 y volvieron 4

        var operacion = Assert.Single(await PendientesAsync(), o => o.Tipo == OperacionPendiente.Devolucion);
        Assert.Equal(("E340000000001", 40m), (operacion.Devolucion!.ENcf, operacion.Devolucion.Total));

        var turno = (await _caja.Obtener<IPosLocal>().ObtenerTurnoAbiertoAsync(CancellationToken.None))!;
        var cuadre = await _caja.Obtener<IPosLocal>().CalcularCuadreAsync(turno, CancellationToken.None);
        // No se entrega dinero: la nota queda como crédito a favor, el efectivo no cambia y la gaveta no se abre.
        Assert.Equal((0m, 1100m), (cuadre.Reembolsos, cuadre.EfectivoEsperado));
        Assert.Equal(FormaReembolso.CreditoAFavor, devolucion.Valor.Forma);
        Assert.False(_termica.Gavetas.Last());
        Assert.DoesNotContain("Reembolso", _termica.Tickets.Last().ComoTexto());

        // No se puede devolver más de lo que queda (6).
        var otra = await devoluciones.BuscarVentaAsync(venta.Valor.Numero, CancellationToken.None);
        Assert.Equal(6m, otra.Valor!.Lineas.Single().Disponible);
        var exceso = await devoluciones.RegistrarAsync(otra.Valor, [new DatosLineaDevolucion(linea.LineaVentaId, 7)], "Exceso",
            Pin, FormatoImpresion.Termica80, CancellationToken.None);
        Assert.Contains("como máximo 6", exceso.Error);

        // Una venta de otra caja no se encuentra sin servidor.
        Assert.False((await devoluciones.BuscarVentaAsync("C1-000001", CancellationToken.None)).Exitoso);

        // Solo el número de factura completo o el e-NCF: ni el consecutivo suelto ni el número o e-NCF de la nota.
        Assert.True((await devoluciones.BuscarVentaAsync(" " + venta.Valor.Numero.ToLowerInvariant(), CancellationToken.None)).Exitoso);
        var suelto = await devoluciones.BuscarVentaAsync("1", CancellationToken.None);
        Assert.Contains("número de factura completo", suelto.Error);
        Assert.False((await devoluciones.BuscarVentaAsync(devolucion.Valor.Numero, CancellationToken.None)).Exitoso);
        Assert.Contains("nota de crédito", (await devoluciones.BuscarVentaAsync("E340000000001", CancellationToken.None)).Error);
    }

    [Fact]
    public async Task La_devolucion_del_turno_se_lista_y_se_reimprime_como_copia_sin_abrir_la_gaveta()
    {
        await AgregarAsync("CLV-3", 10);
        var venta = await CobrarAsync(null, new DatosPago(MetodoPago.Efectivo, 100m, null));
        Assert.True(venta.Exitoso, venta.Error);
        var devoluciones = _caja.Obtener<IDevolucionService>();
        var encontrada = (await devoluciones.BuscarVentaAsync(venta.Valor!.Numero, CancellationToken.None)).Valor!;
        var registrada = await devoluciones.RegistrarAsync(encontrada, [new DatosLineaDevolucion(encontrada.Lineas[0].LineaVentaId, 2)], "Sobrante",
            Pin, FormatoImpresion.Termica80, CancellationToken.None);
        Assert.True(registrada.Exitoso, registrada.Error);

        var listada = Assert.Single(await devoluciones.ListarDelTurnoAsync(CancellationToken.None));
        Assert.Equal((registrada.Valor!.Id, "E340000000001", venta.Valor.Numero, 20m), (listada.Id, listada.ENcf, listada.NumeroVenta, listada.Total));

        var copia = await devoluciones.ReimprimirAsync(listada.Id, FormatoImpresion.Termica80, CancellationToken.None);

        Assert.True(copia.Exitoso, copia.Mensaje);
        var ticket = _termica.Tickets.Last();
        Assert.Contains("*** COPIA ***", ticket.ComoTexto());
        Assert.EndsWith("(copia)", ticket.Titulo);
        Assert.False(_termica.Gavetas.Last());
        // También se busca por número completo, solo por el consecutivo o por el e-NCF de la nota.
        foreach (var texto in new[] { listada.Numero, "1", " e340000000001 " })
        {
            var otra = await devoluciones.ReimprimirAsync(texto, FormatoImpresion.Termica80, CancellationToken.None);
            Assert.True(otra.Exitoso, otra.Mensaje);
            Assert.Contains("*** COPIA ***", _termica.Tickets.Last().ComoTexto());
        }

        // Una que no está aquí y no tiene forma de número de otra caja: se pide el número completo o el e-NCF.
        Assert.Contains("Si es de otra caja", (await devoluciones.ReimprimirAsync("99", FormatoImpresion.Termica80, CancellationToken.None)).Mensaje);

        await using var db = await DbAsync();
        Assert.Equal(4, await db.RegistrosAuditoria.CountAsync(r => r.Operacion == "Reimpresion" && r.Entidad == "Devolucion"));
    }

    [Fact]
    public async Task Las_notas_se_buscan_con_parte_del_numero_y_el_detalle_muestra_lo_vendido_y_lo_ya_devuelto()
    {
        await AgregarAsync("CLV-3", 10);
        var venta = await CobrarAsync(null, new DatosPago(MetodoPago.Efectivo, 100m, null));
        Assert.True(venta.Exitoso, venta.Error);
        var devoluciones = _caja.Obtener<IDevolucionService>();
        foreach (var cantidad in new[] { 2m, 3m })
        {
            var encontrada = (await devoluciones.BuscarVentaAsync(venta.Valor!.Numero, CancellationToken.None)).Valor!;
            var registrada = await devoluciones.RegistrarAsync(encontrada, [new DatosLineaDevolucion(encontrada.Lineas[0].LineaVentaId, cantidad)], "Sobrante",
                Pin, FormatoImpresion.Termica80, CancellationToken.None);
            Assert.True(registrada.Exitoso, registrada.Error);
        }

        // Sin texto: las del turno. Con parte del número: todas las que coinciden, la más reciente primero.
        Assert.Equal(2, (await devoluciones.BuscarNotasAsync(null, CancellationToken.None)).Count);
        var encontradas = await devoluciones.BuscarNotasAsync("dev-", CancellationToken.None);
        Assert.Equal(["E340000000002", "E340000000001"], encontradas.Select(n => n.ENcf));
        Assert.Single(await devoluciones.BuscarNotasAsync("E340000000001", CancellationToken.None));
        Assert.Empty(await devoluciones.BuscarNotasAsync("no-existe", CancellationToken.None));

        var detalle = await devoluciones.ObtenerDetalleAsync(encontradas[1].Id, CancellationToken.None);
        Assert.True(detalle.Exitoso, detalle.Error);
        var linea = Assert.Single(detalle.Valor!.Lineas);
        // Vendió 10, esta nota devolvió 2 y entre las dos notas van 5.
        Assert.Equal((10m, 2m, 5m), (linea.Vendida, linea.EstaNota, linea.YaDevuelto));
        Assert.Equal((venta.Valor!.Numero, 20m, false), (detalle.Valor.NumeroVenta, detalle.Valor.Total, detalle.Valor.DeOtraCaja));

        // Por número completo o e-NCF también; una que no está aquí y sin forma de número pide el número completo.
        Assert.Equal(encontradas[0].Id, (await devoluciones.ObtenerDetalleAsync(" e340000000002 ", CancellationToken.None)).Valor!.Id);
        Assert.Contains("Si es de otra caja", (await devoluciones.ObtenerDetalleAsync("xyz", CancellationToken.None)).Error);
    }

    [Fact]
    public async Task La_nota_de_credito_se_usa_como_forma_de_pago_hasta_su_saldo()
    {
        // Venta de 100 y devolución de 4 clavos: nota de crédito E340000000001 por 40.
        await AgregarAsync("CLV-3", 10);
        var original = await CobrarAsync(null, new DatosPago(MetodoPago.Efectivo, 100m, null));
        Assert.True(original.Exitoso, original.Error);
        var devoluciones = _caja.Obtener<IDevolucionService>();
        var encontrada = (await devoluciones.BuscarVentaAsync(original.Valor!.Numero, CancellationToken.None)).Valor!;
        var nota = await devoluciones.RegistrarAsync(encontrada, [new DatosLineaDevolucion(encontrada.Lineas[0].LineaVentaId, 4)], "Sobrante",
            Pin, FormatoImpresion.Termica80, CancellationToken.None);
        Assert.True(nota.Exitoso, nota.Error);
        const string encf = "E340000000001";

        // Paga 20 de otra compra con la nota (el e-NCF se acepta en minúsculas y con espacios).
        await AgregarAsync("CLV-3", 2);
        var conNota = await CobrarAsync(null, new DatosPago(MetodoPago.NotaCredito, 20m, " e340000000001 "));
        Assert.True(conNota.Exitoso, conNota.Error);
        var saldo = (await PuntoVenta.ConsultarNotaCreditoAsync(encf, CancellationToken.None)).Valor!;
        Assert.Equal((40m, 20m, 20m), (saldo.Total, saldo.Usado, saldo.Disponible));

        // No se puede usar más de lo que le queda.
        await AgregarAsync("CLV-3", 3);
        var deMas = await CobrarAsync(null, new DatosPago(MetodoPago.NotaCredito, 30m, encf));
        Assert.Contains("solo le quedan RD$ 20.00", deMas.Error);

        // Lo que queda (20) más efectivo; la nota no da cambio y no cuenta como efectivo en el cierre.
        var mixto = await CobrarAsync(null, new DatosPago(MetodoPago.NotaCredito, 20m, encf), new DatosPago(MetodoPago.Efectivo, 10m, null));
        Assert.True(mixto.Exitoso, mixto.Error);
        Assert.Equal(0m, (await PuntoVenta.ConsultarNotaCreditoAsync(encf, CancellationToken.None)).Valor!.Disponible);

        var turno = (await _caja.Obtener<IPosLocal>().ObtenerTurnoAbiertoAsync(CancellationToken.None))!;
        var cuadre = await _caja.Obtener<IPosLocal>().CalcularCuadreAsync(turno, CancellationToken.None);
        Assert.Equal(1110m, cuadre.EfectivoEsperado);   // fondo 1,000 + 100 + 10
        Assert.Equal(40m, cuadre.Cobros.Single(c => c.Metodo == MetodoPago.NotaCredito).Monto);

        // Una nota que no es de esta caja necesita el servidor; un texto que no es E34 se rechaza.
        await AgregarAsync("CLV-3", 1);
        Assert.Contains("otra caja", (await CobrarAsync(null, new DatosPago(MetodoPago.NotaCredito, 10m, "E340000000099"))).Error);
        Assert.Contains("no es el e-NCF de una nota de crédito", (await PuntoVenta.ConsultarNotaCreditoAsync("E320000000001", CancellationToken.None)).Error);

        // También se busca por el número de la devolución (completo, en minúsculas, o solo el consecutivo): devuelve su e-NCF.
        foreach (var numero in new[] { nota.Valor!.Numero, " " + nota.Valor.Numero.ToLowerInvariant(), "1" })
        {
            Assert.Equal(encf, (await PuntoVenta.ConsultarNotaCreditoAsync(numero, CancellationToken.None)).Valor!.ENcf);
        }

        // Una devolución de otra caja por su número necesita el servidor; un texto cualquiera pide el e-NCF o el número.
        Assert.Contains("no hay conexión", (await PuntoVenta.ConsultarNotaCreditoAsync("DEV-0199-000001", CancellationToken.None)).Error);
        Assert.Contains("no es una nota de crédito de esta caja", (await PuntoVenta.ConsultarNotaCreditoAsync("abc", CancellationToken.None)).Error);
    }

    [Fact]
    public async Task Sin_e_ncf_E34_la_devolucion_no_se_guarda()
    {
        await using (var db = await DbAsync())
        {
            await db.SecuenciasNcf.Where(s => s.Tipo == TipoComprobanteFiscal.NotaCredito).ExecuteUpdateAsync(u => u.SetProperty(s => s.Siguiente, 3));
        }

        await AgregarAsync("CLV-3", 2);
        var venta = await CobrarAsync(null, new DatosPago(MetodoPago.Efectivo, 20m, null));
        var encontrada = (await _caja.Obtener<IDevolucionService>().BuscarVentaAsync(venta.Valor!.Numero, CancellationToken.None)).Valor!;

        var resultado = await _caja.Obtener<IDevolucionService>().RegistrarAsync(encontrada, [new DatosLineaDevolucion(encontrada.Lineas[0].LineaVentaId, 1)],
            "Defecto", Pin, FormatoImpresion.Termica80, CancellationToken.None);

        Assert.Contains("No hay e-NCF E34", resultado.Error);
        await using var lectura = await DbAsync();
        Assert.Equal(0, await lectura.Devoluciones.CountAsync());
    }

    [Fact]
    public async Task El_envio_exige_telefono_de_contacto()
    {
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 20);
        var cemento = Venta.Lineas.Single();
        var sinTelefono = new DatosConduceDto(DestinoConduce.Domicilio, "Calle 5 #12", "Ana", " ", [new LineaConduceEnCurso(cemento.Id, 20)]);

        var venta = await CobrarAsync(new OpcionesCobro(Pin, sinTelefono), new DatosPago(MetodoPago.Efectivo, 20000m, null));

        Assert.False(venta.Exitoso);
        Assert.Contains("teléfono", venta.Error);
        await using var db = await DbAsync();
        Assert.Equal(0, await db.Ventas.CountAsync());   // no se guardó nada
    }

    [Fact]
    public async Task El_conduce_se_guarda_con_la_venta_y_se_imprime()
    {
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 20);
        await AgregarAsync("CLV-3", 5);
        var cemento = Venta.Lineas.First(l => l.Producto.Codigo == "CEM-425");
        var conduce = new DatosConduceDto(DestinoConduce.Obra, "Residencial Las Palmas, lote 4", "Ing. Pérez", "809-555-1111",
            [new LineaConduceEnCurso(cemento.Id, 15)]);

        var venta = await CobrarAsync(new OpcionesCobro(Pin, conduce), new DatosPago(MetodoPago.Efectivo, 9100m, null));

        Assert.True(venta.Exitoso, venta.Error);
        Assert.Contains("CONDUCE DE DESPACHO", _termica.Tickets.Last().ComoTexto());
        await using var db = await DbAsync();
        var guardado = await db.Conduces.Include(c => c.Lineas).SingleAsync();
        Assert.Equal((venta.Valor!.Id, 15m, cemento.Id), (guardado.VentaId, guardado.Lineas.Single().Cantidad, guardado.Lineas.Single().LineaVentaId));
        Assert.Equal(1, guardado.Numero);   // consecutivo propio de conduces (CD-0101-000001), no el de la venta
        Assert.DoesNotContain("FAC", guardado.NumeroTexto);

        var operaciones = await PendientesAsync();
        Assert.Equal([OperacionPendiente.TurnoAbierto, OperacionPendiente.Venta, OperacionPendiente.Conduce], operaciones.Select(o => o.Tipo));
        Assert.Equal(DestinoConduce.Obra, (DestinoConduce)operaciones[2].Conduce!.Destino);
    }

    [Fact]
    public async Task El_conduce_imprime_la_politica_del_tipo_y_su_codigo_de_barras()
    {
        await ElegirAsync(_constructora);
        await AgregarAsync("CEM-425", 20);
        await AgregarAsync("CLV-3", 5);
        var cemento = Venta.Lineas.First(l => l.Producto.Codigo == "CEM-425");
        var conduce = new DatosConduceDto(DestinoConduce.Obra, "Residencial Las Palmas, lote 4", "Ing. Pérez", "809-555-1111",
            [new LineaConduceEnCurso(cemento.Id, 15)]);
        var venta = await CobrarAsync(new OpcionesCobro(Pin, conduce), new DatosPago(MetodoPago.Efectivo, 9100m, null));
        Assert.True(venta.Exitoso, venta.Error);

        string numero;
        await using (var db = await DbAsync())
        {
            numero = (await db.Conduces.SingleAsync()).NumeroTexto;
            // La política fija del tipo "Conduce" la edita el panel y baja replicada a la caja (no va en ningún e-CF).
            db.PoliticasDocumento.Add(PoliticaDocumento.Replicar(
                Guid.CreateVersion7(), TipoDocumento.Conduce, "Verifique la mercancía al recibir. No se aceptan reclamos posteriores.", 1, false));
            await db.SaveChangesAsync();
        }

        _termica.Tickets.Clear();
        var impresion = await _caja.Obtener<IServicioImpresion>().ImprimirConduceAsync(venta.Valor!.Id, FormatoImpresion.Termica80, CancellationToken.None);
        Assert.True(impresion.Exitoso, impresion.Mensaje);

        var ticket = _termica.Tickets.Last();
        var texto = ticket.ComoTexto();
        Assert.Contains("Verifique la mercancía al recibir", texto);   // la política del tipo se imprime
        Assert.Equal(numero, ticket.CodigoBarras);
    }

    private static DateOnly HoraHoy() => ConPOS.Comun.Dominio.Comun.HoraDominicana.Fecha(DateTimeOffset.UtcNow);

    private sealed class TermicaFalsa : IImpresoraTermica
    {
        public List<DocumentoTexto> Tickets { get; } = [];
        public List<bool> Gavetas { get; } = [];

        public Task ImprimirAsync(string impresora, DocumentoTexto documento, bool abrirGaveta, CancellationToken cancellationToken)
        {
            Tickets.Add(documento);
            Gavetas.Add(abrirGaveta);
            return Task.CompletedTask;
        }

        public Task AbrirGavetaAsync(string impresora, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
