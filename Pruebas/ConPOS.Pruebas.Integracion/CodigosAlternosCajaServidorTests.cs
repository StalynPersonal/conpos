using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Códigos de barras alternos de punta a punta: se definen en el servidor, no se repiten entre productos, llegan a la caja
/// y escanear cualquiera vende el mismo producto (mismo inventario). Quitar uno en el servidor lo quita en la caja.
/// </summary>
public sealed class CodigosAlternosCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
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

    private Task<ProductoDetalleDto?> DetalleAsync(Guid id) =>
        servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(id, CancellationToken.None));

    private static GuardarProductoDto Edicion(ProductoDetalleDto d, string? principal, IReadOnlyList<string>? alternos) =>
        new(d.Codigo, principal, d.Nombre, d.Descripcion, d.CategoriaId, d.MarcaId, d.UnidadBaseId, d.TasaItbis, d.StockMinimo, d.Conversiones, d.Precios, null, alternos);

    private Task GuardarAsync(Guid id, GuardarProductoDto dto) =>
        servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(id, dto, CancellationToken.None));

    [Fact]
    public async Task Cualquier_codigo_alterno_vende_el_mismo_producto_en_la_caja_y_no_se_repite_entre_productos()
    {
        var (ron, almacen) = await Entorno.ProductoAsync("RON-ALT", precio: 590m, cantidad: 24, costo: 400m);
        var (vino, _) = await Entorno.ProductoAsync("VINO-ALT", precio: 450m, cantidad: 10, costo: 300m);
        await GuardarAsync(ron, Edicion((await DetalleAsync(ron))!, "7460000009001", ["7460000009002", "0087000009003"]));
        Assert.Equal(["0087000009003", "7460000009002"], (await DetalleAsync(ron))!.CodigosAlternos);

        // Otro producto no puede usar un alterno del ron, ni como alterno ni como principal; y el ron no puede tomar el principal del vino.
        await GuardarAsync(vino, Edicion((await DetalleAsync(vino))!, "7460000009100", null));
        var detalleVino = (await DetalleAsync(vino))!;
        var detalleRon = (await DetalleAsync(ron))!;
        var error = await Assert.ThrowsAsync<DominioException>(() => GuardarAsync(vino, Edicion(detalleVino, "7460000009100", ["7460000009002"])));
        Assert.Contains("ya pertenece a otro producto", error.Message);
        await Assert.ThrowsAsync<DominioException>(() => GuardarAsync(vino, Edicion(detalleVino, "0087000009003", null)));
        await Assert.ThrowsAsync<DominioException>(() => GuardarAsync(ron, Edicion(detalleRon, "7460000009001", ["7460000009100"])));

        // El buscador del panel lo encuentra por el alterno.
        var pagina = await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s => s.BuscarAsync(new FiltroProductosDto("0087000009003"), CancellationToken.None));
        Assert.Equal("RON-ALT", Assert.Single(pagina.Elementos).Codigo);
        var existencias = await servidor.EjecutarAsync<IInventarioService, PaginaDto<ExistenciaDto>>(s =>
            s.BuscarExistenciasAsync(new FiltroExistenciasDto(Texto: "0087000009003"), CancellationToken.None));
        Assert.Equal("RON-ALT", Assert.Single(existencias.Elementos).Codigo);   // también en Inventario

        // La caja recibe los alternos: escanear cualquiera trae el ron en su unidad base.
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var catalogo = caja.Obtener<ICatalogoLocal>();
        var porAlterno = (await catalogo.ObtenerParaVentaAsync("0087000009003", CancellationToken.None))!;
        Assert.Equal((ron, (await DetalleAsync(ron))!.UnidadBaseId), (porAlterno.Id, porAlterno.UnidadSugeridaId));
        Assert.Equal("RON-ALT", Assert.Single(await catalogo.BuscarAsync("7460000009002", 10, CancellationToken.None)).Codigo);

        // Vender por un alterno descuenta el inventario del mismo producto, en la caja y en el servidor.
        Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(porAlterno, 2, porAlterno.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var cobrada = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 1180m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobrada.Exitoso, cobrada.Error);
        Assert.Equal(22m, (await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(ron, CancellationToken.None)).CantidadEstimada);
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Equal(22m, await Entorno.ExistenciaServidorAsync(ron, almacen));

        // Se quita un alterno en el servidor: tras sincronizar, la caja ya no lo reconoce y el otro sigue sirviendo.
        await GuardarAsync(ron, Edicion((await DetalleAsync(ron))!, "7460000009001", ["7460000009002"]));
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Null(await catalogo.ObtenerParaVentaAsync("0087000009003", CancellationToken.None));
        Assert.Equal(ron, (await catalogo.ObtenerParaVentaAsync("7460000009002", CancellationToken.None))!.Id);

        // El código liberado ya lo puede usar otro producto.
        await GuardarAsync(vino, Edicion((await DetalleAsync(vino))!, "7460000009100", ["0087000009003"]));
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Equal(vino, (await catalogo.ObtenerParaVentaAsync("0087000009003", CancellationToken.None))!.Id);
    }

    [Fact]
    public async Task Hacer_principal_un_alterno_intercambia_los_codigos_y_ambos_siguen_vendiendo()
    {
        // En la ficha, "Hacer principal" sube un alterno al primer lugar: el viejo principal pasa a ser alterno, en el mismo guardado.
        var (cerveza, _) = await Entorno.ProductoAsync("CERV-ALT", precio: 125m, cantidad: 48, costo: 80m);
        await GuardarAsync(cerveza, Edicion((await DetalleAsync(cerveza))!, "7460000009501", ["7460000009502", "7460000009503"]));

        await GuardarAsync(cerveza, Edicion((await DetalleAsync(cerveza))!, "7460000009502", ["7460000009501", "7460000009503"]));

        var detalle = (await DetalleAsync(cerveza))!;
        Assert.Equal("7460000009502", detalle.CodigoBarras);
        Assert.Equal(["7460000009501", "7460000009503"], detalle.CodigosAlternos!);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        foreach (var codigo in new[] { "7460000009501", "7460000009502", "7460000009503" })
        {
            Assert.Equal(cerveza, (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!.Id);
        }
    }
}
