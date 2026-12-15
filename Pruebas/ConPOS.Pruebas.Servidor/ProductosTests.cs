using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

public sealed class ProductosTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private IReadOnlyList<UnidadDto> _unidades = [];
    private IReadOnlyList<ListaPrecioDto> _listas = [];
    private Guid _categoria;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        _unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        _listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        _categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First().Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Guid Unidad(string codigo) => _unidades.Single(u => u.Codigo == codigo).Id;
    private Guid Lista(string nombre) => _listas.Single(l => l.Nombre == nombre).Id;

    private GuardarProductoDto Cemento(string codigo, string? barras = null, decimal precio = 545m) => new(
        codigo, barras, "Cemento gris Portland 42.5 kg", null, _categoria, null, Unidad("FUNDA"), TasaItbis.General, 200,
        [new ConversionDto(Unidad("PAQ"), 40, null)],
        [
            new PrecioDto(Lista(ListaPrecio.Detalle), 0, precio, null),
            new PrecioDto(Lista(ListaPrecio.Detalle), 10, 520m, "Mayorista"),
            new PrecioDto(Lista(ListaPrecio.Mayorista), 0, 515m, null),
        ]);

    [Fact]
    public void La_configuracion_inicial_crea_unidades_listas_y_categoria()
    {
        Assert.Contains(_unidades, u => u is { Codigo: "M", PermiteDecimales: true });
        Assert.Contains(_unidades, u => u is { Codigo: "UND", PermiteDecimales: false });
        Assert.Single(_listas, l => l.EsPredeterminada && l.Nombre == ListaPrecio.Detalle);
        Assert.NotEqual(Guid.Empty, _categoria);
    }

    [Fact]
    public async Task Crear_buscar_y_simular_precio()
    {
        var id = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(Cemento("CEM-425", "7460000000123"), CancellationToken.None));

        var detalle = await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(id, CancellationToken.None));
        Assert.NotNull(detalle);
        Assert.Equal(3, detalle.Precios.Count);
        Assert.Single(detalle.Conversiones);
        Assert.True(detalle.ChangeVersion > 0);

        var porNombre = await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s =>
            s.BuscarAsync(new FiltroProductosDto("portland"), CancellationToken.None));
        Assert.Contains(porNombre.Elementos, p => p.Id == id && p.PrecioDetalle == 545m && p.Unidad == "FUNDA");

        var porBarras = await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s =>
            s.BuscarAsync(new FiltroProductosDto("7460000000123"), CancellationToken.None));
        Assert.Equal(id, Assert.Single(porBarras.Elementos).Id);

        // 1 paquete = 40 fundas → escalón mayorista (desde 10) → 520 × 40.
        var precio = await servidor.EjecutarAsync<IProductoService, ResultadoPrecioDto>(s =>
            s.SimularPrecioAsync(new SimularPrecioDto(id, 1, Unidad("PAQ"), null), CancellationToken.None));
        Assert.Equal(20800m, precio.Total);
        Assert.Equal("Mayorista", precio.Etiqueta);
        Assert.Equal(ListaPrecio.Detalle, precio.Lista);
    }

    [Fact]
    public async Task No_permite_codigos_ni_codigos_de_barras_repetidos()
    {
        await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(Cemento("CEM-BLA", "7460000000999"), CancellationToken.None));

        var codigoRepetido = await Assert.ThrowsAsync<DominioException>(() =>
            servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(Cemento("cem-bla"), CancellationToken.None)));
        Assert.Contains("CEM-BLA", codigoRepetido.Message);

        var barrasRepetidas = await Assert.ThrowsAsync<DominioException>(() =>
            servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(Cemento("CEM-OTRO", "7460000000999"), CancellationToken.None)));
        Assert.Contains("7460000000999", barrasRepetidas.Message);
    }

    [Fact]
    public async Task Sin_precio_de_detalle_no_se_crea()
    {
        var dto = Cemento("SIN-PRECIO") with { Precios = [new PrecioDto(Lista(ListaPrecio.Mayorista), 0, 500m, null)] };

        var error = await Assert.ThrowsAsync<DominioException>(() =>
            servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(dto, CancellationToken.None)));
        Assert.Contains("lista predeterminada", error.Message);
    }

    [Fact]
    public async Task Cambiar_precios_elimina_logicamente_y_sube_versiones_para_las_cajas()
    {
        var id = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(Cemento("CEM-CAMBIO"), CancellationToken.None));
        long VersionPrecioDetalle()
        {
            using var alcance = servidor.Services.CreateScope();
            return alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>().PreciosProducto
                .Single(p => p.ProductoId == id && p.CantidadMinima == 0 && p.Precio > 530 && !p.Eliminado).ChangeVersion;
        }

        var versionAntes = VersionPrecioDetalle();

        // Nuevo precio de detalle y se quita la lista Mayorista.
        var cambio = Cemento("CEM-CAMBIO", precio: 560m) with
        {
            Precios = [new PrecioDto(Lista(ListaPrecio.Detalle), 0, 560m, null), new PrecioDto(Lista(ListaPrecio.Detalle), 10, 520m, "Mayorista")],
        };
        await servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(id, cambio, CancellationToken.None));

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var precios = await db.PreciosProducto.Where(p => p.ProductoId == id).ToListAsync();

        Assert.Single(precios, p => p is { Eliminado: true, Precio: 515m });
        Assert.True(VersionPrecioDetalle() > versionAntes);
        Assert.Equal(560m, precios.Single(p => p is { CantidadMinima: 0, Eliminado: false }).Precio);

        var auditoria = await db.RegistrosAuditoria.Where(r => r.Entidad == "PrecioProducto").Select(r => r.Operacion).ToListAsync();
        Assert.Contains(RegistroAuditoria.Modificar, auditoria);
        Assert.Contains(RegistroAuditoria.Eliminar, auditoria);
    }

    [Fact]
    public async Task La_unidad_base_se_corrige_sin_movimientos_y_despues_no_se_puede_cambiar()
    {
        var id = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(Cemento("CEM-BASE"), CancellationToken.None));
        Assert.False((await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(id, CancellationToken.None)))!.TieneMovimientos);

        // Sin movimientos: se corrige (FUNDA -> UND).
        await servidor.EjecutarAsync<IProductoService>(s =>
            s.ActualizarAsync(id, Cemento("CEM-BASE") with { UnidadBaseId = Unidad("UND") }, CancellationToken.None));
        var corregido = await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(id, CancellationToken.None));
        Assert.Equal(Unidad("UND"), corregido!.UnidadBaseId);

        // Con un movimiento de inventario ya no.
        var almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).First().Id;
        await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), id, almacen, TipoMovimiento.Compra, 10, 100m, "Prueba", null, DateTimeOffset.UtcNow),
            CancellationToken.None));
        Assert.True((await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(id, CancellationToken.None)))!.TieneMovimientos);

        var error = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IProductoService>(s =>
            s.ActualizarAsync(id, Cemento("CEM-BASE") with { UnidadBaseId = Unidad("FUNDA") }, CancellationToken.None)));
        Assert.Contains("ya tiene movimientos", error.Message);
    }

    [Fact]
    public async Task Catalogos_simples_crear_y_desactivar()
    {
        var marca = await servidor.EjecutarAsync<ICatalogoService, MarcaDto>(s => s.GuardarMarcaAsync(new MarcaDto(Guid.Empty, "Truper", true), CancellationToken.None));
        await servidor.EjecutarAsync<ICatalogoService, MarcaDto>(s => s.GuardarMarcaAsync(marca with { Activa = false }, CancellationToken.None));

        var activas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<MarcaDto>>(s => s.ListarMarcasAsync(true, CancellationToken.None));
        Assert.DoesNotContain(activas, m => m.Id == marca.Id);

        var unidadRepetida = await Assert.ThrowsAsync<DominioException>(() =>
            servidor.EjecutarAsync<ICatalogoService, UnidadDto>(s => s.GuardarUnidadAsync(new UnidadDto(Guid.Empty, "und", "Otra", false, true), CancellationToken.None)));
        Assert.Contains("UND", unidadRepetida.Message);
    }
}
