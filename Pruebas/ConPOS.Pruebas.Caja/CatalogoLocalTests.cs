using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

public sealed class CatalogoLocalTests : IAsyncLifetime
{
    private CajaPruebas _caja = null!;
    private Unidad _und = null!, _metro = null!, _caja50 = null!;
    private ListaPrecio _detalle = null!, _contratistas = null!;
    private Producto _clavo = null!, _cable = null!;

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync();
        _und = new Unidad("UND", "Unidad", false);
        _metro = new Unidad("M", "Metro", true);
        _caja50 = new Unidad("CAJA", "Caja", false);
        _detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        _contratistas = new ListaPrecio("Contratistas", esPredeterminada: false);
        var categoria = new Categoria("General");

        _clavo = new Producto("CLV-3", "7460000000011", "Clavo corriente 3\"", null, categoria.Id, null, _und.Id, TasaItbis.General, 100);
        _clavo.ReemplazarConversiones([new DatosConversion(_caja50.Id, 50, "7460000000028")]);
        _clavo.ReemplazarPrecios(
        [
            new DatosPrecio(_detalle.Id, 0, 10m, null),
            new DatosPrecio(_detalle.Id, 50, 8.5m, "Mayorista"),
            new DatosPrecio(_contratistas.Id, 0, 9m, null),
        ], _detalle.Id);

        _cable = new Producto("CAB-12N", null, "Cable THHN #12 negro", null, categoria.Id, null, _metro.Id, TasaItbis.General, 0);
        _cable.ReemplazarPrecios([new DatosPrecio(_detalle.Id, 0, 38m, null)], _detalle.Id);

        var inactivo = new Producto("VIEJO", null, "Clavo descontinuado", null, categoria.Id, null, _und.Id, TasaItbis.General, 0);
        inactivo.ReemplazarPrecios([new DatosPrecio(_detalle.Id, 0, 1m, null)], _detalle.Id);
        inactivo.CambiarEstado(false);

        await using var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        db.AddRange(_und, _metro, _caja50, _detalle, _contratistas, categoria, _clavo, _cable, inactivo);
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _caja.DisposeAsync();

    private ICatalogoLocal Catalogo => _caja.Obtener<ICatalogoLocal>();

    [Fact]
    public async Task Busca_por_nombre_parcial_sin_distinguir_mayusculas_y_omite_inactivos()
    {
        var resultado = await Catalogo.BuscarAsync("clavo", 20, CancellationToken.None);

        var clavo = Assert.Single(resultado);
        Assert.Equal("CLV-3", clavo.Codigo);
        Assert.Equal(10m, clavo.PrecioDetalle);
        Assert.Equal("UND", clavo.UnidadBase);
    }

    [Fact]
    public async Task Busca_por_varias_palabras_en_cualquier_orden()
    {
        var cable = Assert.Single(await Catalogo.BuscarAsync("12 cable", 20, CancellationToken.None));
        var porCodigoYNombre = Assert.Single(await Catalogo.BuscarAsync("cab negro", 20, CancellationToken.None));

        Assert.Equal("CAB-12N", cable.Codigo);
        Assert.Equal("CAB-12N", porCodigoYNombre.Codigo);
        Assert.Empty(await Catalogo.BuscarAsync("cable rojo", 20, CancellationToken.None));
    }

    [Fact]
    public async Task Con_menos_de_3_caracteres_solo_encuentra_el_codigo_exacto()
    {
        await using (var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync())
        {
            var corto = new Producto("M1", null, "Masilla 1 kg", null, _clavo.CategoriaId, null, _und.Id, TasaItbis.General, 0);
            corto.ReemplazarPrecios([new DatosPrecio(_detalle.Id, 0, 120m, null)], _detalle.Id);
            db.Add(corto);
            await db.SaveChangesAsync();
        }

        Assert.Empty(await Catalogo.BuscarAsync("c", 20, CancellationToken.None));
        Assert.Empty(await Catalogo.BuscarAsync("ca", 20, CancellationToken.None));
        Assert.Empty(await Catalogo.BuscarAsync("c a", 20, CancellationToken.None));
        Assert.Equal("M1", Assert.Single(await Catalogo.BuscarAsync("m1", 20, CancellationToken.None)).Codigo);
        Assert.Equal("CAB-12N", Assert.Single(await Catalogo.BuscarAsync("cab", 20, CancellationToken.None)).Codigo);
    }

    [Fact]
    public async Task Cambiar_la_unidad_de_una_linea_recalcula_el_precio_y_junta_lineas_iguales()
    {
        var venta = _caja.Obtener<IVentaEnCurso>();
        var clavo = (await Catalogo.ObtenerParaVentaAsync("CLV-3", CancellationToken.None))!;

        // Escaneado por libra (UND) y luego cambiado a CAJA en la misma línea: 1 caja = 50 a precio Mayorista (8.50).
        Assert.True((await venta.AgregarAsync(clavo, 1, _und.Id, CancellationToken.None)).Exitoso);
        var linea = venta.Lineas.Single();
        Assert.True((await venta.CambiarUnidadAsync(linea.Id, _caja50.Id, CancellationToken.None)).Exitoso);
        var enCaja = venta.Lineas.Single();
        Assert.Equal(linea.Id, enCaja.Id);
        Assert.Equal("CAJA", enCaja.Unidad.Codigo);
        Assert.Equal(1m, enCaja.Cantidad);
        Assert.Equal(425m, enCaja.Total);

        // Otra línea en UND cambiada a CAJA se junta con la que ya estaba en CAJA.
        Assert.True((await venta.AgregarAsync(clavo, 1, _und.Id, CancellationToken.None)).Exitoso);
        var otra = venta.Lineas.Single(l => l.Unidad.UnidadId == _und.Id);
        Assert.True((await venta.CambiarUnidadAsync(otra.Id, _caja50.Id, CancellationToken.None)).Exitoso);
        var juntas = venta.Lineas.Single();
        Assert.Equal(2m, juntas.Cantidad);
        Assert.Equal(850m, juntas.Total);

        Assert.False((await venta.CambiarUnidadAsync(juntas.Id, _metro.Id, CancellationToken.None)).Exitoso);
        venta.Limpiar();
    }

    [Fact]
    public async Task El_codigo_de_barras_de_la_caja_sugiere_vender_por_caja()
    {
        var porProducto = await Catalogo.ObtenerParaVentaAsync("7460000000011", CancellationToken.None);
        var porPresentacion = await Catalogo.ObtenerParaVentaAsync("7460000000028", CancellationToken.None);
        var porCodigo = await Catalogo.ObtenerParaVentaAsync("clv-3", CancellationToken.None);

        Assert.Equal(_und.Id, porProducto!.UnidadSugeridaId);
        Assert.Equal(_caja50.Id, porPresentacion!.UnidadSugeridaId);
        Assert.Equal(_clavo.Id, porCodigo!.Id);
        Assert.Contains(porPresentacion.Unidades, u => u is { Codigo: "CAJA", Factor: 50m });
        Assert.Null(await Catalogo.ObtenerParaVentaAsync("NO-EXISTE", CancellationToken.None));
        Assert.Null(await Catalogo.ObtenerParaVentaAsync("VIEJO", CancellationToken.None));
    }

    [Fact]
    public async Task Calcula_precios_sin_conexion_con_la_misma_regla_del_servidor()
    {
        var detalle = await Catalogo.CalcularPrecioAsync(_clavo.Id, 3, _und.Id, null, CancellationToken.None);
        var unaCaja = await Catalogo.CalcularPrecioAsync(_clavo.Id, 1, _caja50.Id, null, CancellationToken.None);
        var contratista = await Catalogo.CalcularPrecioAsync(_clavo.Id, 3, _und.Id, _contratistas.Id, CancellationToken.None);
        var metros = await Catalogo.CalcularPrecioAsync(_cable.Id, 25.5m, _metro.Id, null, CancellationToken.None);

        Assert.Equal(30m, detalle.Total);
        Assert.Equal(425m, unaCaja.Total);
        Assert.Equal("Mayorista", unaCaja.Etiqueta);
        Assert.Equal(27m, contratista.Total);
        Assert.Equal(969m, metros.Total);
        Assert.Equal(147.81m, metros.Itbis);
    }

    [Fact]
    public async Task No_vende_fracciones_en_unidades_enteras()
    {
        await Assert.ThrowsAsync<DominioException>(() => Catalogo.CalcularPrecioAsync(_clavo.Id, 2.5m, _und.Id, null, CancellationToken.None));
    }
}
