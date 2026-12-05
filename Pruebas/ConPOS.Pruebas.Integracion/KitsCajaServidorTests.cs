using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Kits de punta a punta (fase 16): el kit y sus componentes llegan a la caja real, que muestra la existencia que alcanza,
/// lo vende sin conexión bajando sus componentes, y al sincronizar el servidor descuenta los mismos componentes.
/// </summary>
public sealed class KitsCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task El_kit_se_vende_sin_conexion_y_baja_sus_componentes_en_la_caja_y_en_el_servidor()
    {
        var (tubo, almacen) = await Entorno.ProductoAsync("TUBO-K", precio: 118m, cantidad: 10, costo: 50m);
        var (codo, _) = await Entorno.ProductoAsync("CODO-K", precio: 23.6m, cantidad: 30, costo: 10m);
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var kit = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            "KIT-PLOM", null, "Kit de plomería", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, Comun.Dominio.Catalogo.TasaItbis.General, 0,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, 300m, null)], [new ComponenteDto(tubo, 2), new ComponenteDto(codo, 4)]),
            CancellationToken.None));

        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var inventario = caja.Obtener<IInventarioLocal>();
        Assert.Equal(5m, (await inventario.ObtenerExistenciaAsync(kit, CancellationToken.None)).CantidadEstimada);   // tubos: 10 / 2
        var encontrado = (await caja.Obtener<ICatalogoLocal>().BuscarAsync("Kit de plom", 10, CancellationToken.None)).Single(p => p.Codigo == "KIT-PLOM");
        Assert.Equal((5m, true), (encontrado.ExistenciaEstimada, encontrado.EsKit));

        // Sin conexión: vende 2 kits; la caja ya descuenta los componentes.
        caja.Red.Caido = true;
        var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("KIT-PLOM", CancellationToken.None))!;
        Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(enCaja, 2, enCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var cobrada = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(MetodoPago.Efectivo, 600m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobrada.Exitoso, cobrada.Error);
        Assert.Equal(6m, (await inventario.ObtenerExistenciaAsync(tubo, CancellationToken.None)).CantidadEstimada);    // 10 − 4
        Assert.Equal(22m, (await inventario.ObtenerExistenciaAsync(codo, CancellationToken.None)).CantidadEstimada);   // 30 − 8
        Assert.Equal(3m, (await inventario.ObtenerExistenciaAsync(kit, CancellationToken.None)).CantidadEstimada);

        // Vuelve la conexión: el servidor descuenta los mismos componentes y la caja queda sin pendientes.
        caja.Red.Caido = false;
        var sincronizacion = await caja.SincronizarAsync();
        Assert.True(sincronizacion.Exitosa, sincronizacion.Mensaje);
        Assert.Equal((6m, 22m), (await Entorno.ExistenciaServidorAsync(tubo, almacen), await Entorno.ExistenciaServidorAsync(codo, almacen)));

        var tuboEnCaja = await inventario.ObtenerExistenciaAsync(tubo, CancellationToken.None);
        Assert.Equal((6m, 0m), (tuboEnCaja.CantidadServidor, tuboEnCaja.MovimientosPendientes));
        Assert.Equal(3m, (await inventario.ObtenerExistenciaAsync(kit, CancellationToken.None)).CantidadEstimada);
    }
}
