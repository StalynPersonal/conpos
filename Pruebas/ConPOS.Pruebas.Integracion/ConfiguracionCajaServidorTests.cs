using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Configuración que viaja del panel a las cajas ya registradas: datos de la empresa y la sucursal, descuento máximo,
/// tolerancia del cierre y si se permite vender con existencia negativa. También la búsqueda sin tildes de la caja.
/// </summary>
public sealed class ConfiguracionCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Los_cambios_de_la_empresa_la_sucursal_y_los_parametros_llegan_a_la_caja_registrada()
    {
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var sucursal = (await servidor.EjecutarAsync<IEmpresaService, IReadOnlyList<SucursalDetalleDto>>(s => s.ListarSucursalesAsync(CancellationToken.None))).First();
        Assert.True(sucursal.Cajas >= 1);

        var empresa = await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ObtenerAsync(CancellationToken.None));
        Assert.Equal((50m, true), (empresa.ToleranciaCierre, empresa.PermitirExistenciaNegativa));
        await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarAsync(
            new EmpresaDto(empresa.Nombre, empresa.Rnc, "Ferretería Renovada", "Av. Nueva 1", "809-555-0101"), CancellationToken.None));
        await servidor.EjecutarAsync<IEmpresaService, SucursalDetalleDto>(s => s.ActualizarSucursalAsync(sucursal.Id, "01", "Principal Centro", "Calle 2", "809-555-0202", "centro@ferreteria.do", CancellationToken.None));
        await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarParametrosAsync(new ParametrosCajasDto(20m, true), CancellationToken.None));

        var sincronizacion = await caja.SincronizarAsync();
        Assert.True(sincronizacion.Exitosa, sincronizacion.Mensaje);

        var configuracion = (await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!;
        Assert.Equal(("Ferretería Renovada", "Av. Nueva 1", "809-555-0101"), (configuracion.EmpresaNombre, configuracion.EmpresaDireccion, configuracion.EmpresaTelefono));
        Assert.Equal(("Principal Centro", "Calle 2"), (configuracion.SucursalNombre, configuracion.SucursalDireccion));

        var parametros = caja.Obtener<IParametrosLocales>();
        var locales = await parametros.ObtenerAsync(CancellationToken.None);
        Assert.Equal((20m, true), (locales.ToleranciaCierre, locales.DelServidor));

        // La tolerancia la fija el servidor y desde la caja ya no se cambia; el resto de la configuración sí.
        await parametros.GuardarAsync(locales with { ToleranciaCierre = 999m, FondoSugerido = 500m }, CancellationToken.None);
        locales = await parametros.ObtenerAsync(CancellationToken.None);
        Assert.Equal((20m, 500m), (locales.ToleranciaCierre, locales.FondoSugerido));
    }

    [Fact]
    public async Task El_modo_del_pos_lo_fija_el_panel_por_caja_y_baja_a_la_caja_al_sincronizar()
    {
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var local = caja.Obtener<IAlmacenLocal>();

        // Al registrarse, la caja arranca en modo clásico.
        var inicial = (await local.ObtenerConfiguracionAsync(CancellationToken.None))!;
        Assert.Equal(ModoPos.Clasico, inicial.ModoPos);

        // El panel la pone en táctil; la caja lo recibe al sincronizar.
        await servidor.EjecutarAsync<ITerminalService>(s => s.CambiarModoPosAsync(inicial.TerminalId, ModoPos.Tactil, CancellationToken.None));
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Equal(ModoPos.Tactil, (await local.ObtenerConfiguracionAsync(CancellationToken.None))!.ModoPos);

        // El panel lo ve reflejado en el listado de cajas.
        var enPanel = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None)))
            .Single(t => t.Id == inicial.TerminalId);
        Assert.Equal(ModoPos.Tactil, enPanel.ModoPos);

        // Y puede volver a clásico.
        await servidor.EjecutarAsync<ITerminalService>(s => s.CambiarModoPosAsync(inicial.TerminalId, ModoPos.Clasico, CancellationToken.None));
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Equal(ModoPos.Clasico, (await local.ObtenerConfiguracionAsync(CancellationToken.None))!.ModoPos);
    }

    [Fact]
    public async Task Sin_existencia_negativa_la_caja_no_cobra_lo_que_no_tiene()
    {
        var (producto, _) = await Entorno.ProductoAsync("NEG-01", precio: 100m, cantidad: 3);
        await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarParametrosAsync(new ParametrosCajasDto(50m, false), CancellationToken.None));
        await using var caja = await Entorno.CajaListaParaVenderAsync();

        var venta = caja.Obtener<IVentaEnCurso>();
        var punto = caja.Obtener<IPuntoVentaService>();
        var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("NEG-01", CancellationToken.None))!;
        Assert.True((await venta.AgregarAsync(enCaja, 5, enCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);

        var motivo = await punto.MotivoSinExistenciaAsync(CancellationToken.None);
        Assert.NotNull(motivo);
        Assert.Contains("NEG-01 pide 5 y hay 3", motivo);
        var rechazada = await punto.CobrarAsync([new DatosPago(MetodoPago.Efectivo, 500m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.False(rechazada.Exitoso);

        // Con lo que hay, sí.
        Assert.True((await venta.CambiarCantidadAsync(venta.Lineas.Single().Id, 3, CancellationToken.None)).Exitoso);
        var cobrada = await punto.CobrarAsync([new DatosPago(MetodoPago.Efectivo, 300m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobrada.Exitoso, cobrada.Error);
        Assert.Equal(0m, (await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None)).CantidadEstimada);

        // Sin existencia ya no se puede vender ni una unidad más.
        Assert.True((await venta.AgregarAsync(enCaja, 1, enCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        Assert.NotNull(await punto.MotivoSinExistenciaAsync(CancellationToken.None));
        venta.Limpiar();

        await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarParametrosAsync(new ParametrosCajasDto(50m, true), CancellationToken.None));
    }

    [Fact]
    public async Task La_busqueda_de_la_caja_ignora_tildes_y_la_enie()
    {
        var (producto, _) = await Entorno.ProductoAsync("PINA-01", precio: 50m, cantidad: 10);
        var detalle = (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(producto, CancellationToken.None)))!;
        await servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(producto, new GuardarProductoDto(
            detalle.Codigo, null, "Llave de PIÑA en Ángulo", null, detalle.CategoriaId, null, detalle.UnidadBaseId, detalle.TasaItbis, 0, [],
            detalle.Precios), CancellationToken.None));
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var catalogo = caja.Obtener<ICatalogoLocal>();

        foreach (var texto in new[] { "piña", "pina", "PINA EN ANGULO", "ángulo", "Llave de piña" })
        {
            Assert.Contains(await catalogo.BuscarAsync(texto, 10, CancellationToken.None), p => p.Codigo == "PINA-01");
        }

        Assert.Equal("llave de pina en angulo", FuncionesSqlite.Plano("Llave de PIÑA en Ángulo"));
    }

    [Fact]
    public async Task Una_sucursal_nueva_se_crea_con_su_almacen_principal_y_sin_nombre_repetido()
    {
        var nueva = await servidor.EjecutarAsync<IEmpresaService, SucursalDetalleDto>(s => s.CrearSucursalAsync("02", "Zona Norte", "Santiago", null, null, CancellationToken.None));
        var almacenes = await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None));
        Assert.Contains(almacenes, a => a.SucursalId == nueva.Id && a.EsPrincipal);

        await Assert.ThrowsAsync<DominioException>(() =>
            servidor.EjecutarAsync<IEmpresaService, SucursalDetalleDto>(s => s.CrearSucursalAsync("03", "zona norte", null, null, null, CancellationToken.None)));
    }
}
