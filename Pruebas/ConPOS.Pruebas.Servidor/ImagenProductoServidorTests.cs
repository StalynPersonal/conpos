using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Runtime.Versioning;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Servicios;

namespace ConPOS.Pruebas.Servidor;

/// <summary>
/// La imagen del producto en el panel: el archivo que sube el usuario se reduce a 400 px y se recodifica liviano
/// antes de guardarse, y el servicio la pone, reemplaza y quita por producto.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ImagenProductoServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>PNG de color liso del tamaño pedido (sirve de archivo de entrada en las pruebas).</summary>
    private static byte[] Png(int ancho, int alto)
    {
        using var bitmap = new Bitmap(ancho, alto);
        using (var lienzo = Graphics.FromImage(bitmap))
        {
            lienzo.Clear(Color.SteelBlue);
        }

        using var memoria = new MemoryStream();
        bitmap.Save(memoria, ImageFormat.Png);
        return memoria.ToArray();
    }

    [Fact]
    public void El_procesador_reduce_el_lado_mayor_a_400_y_recodifica_a_jpeg()
    {
        var procesada = new ProcesadorImagenGdi().Redimensionar(Png(1000, 600), 400);

        Assert.Equal(400, procesada.Ancho);
        Assert.Equal(240, procesada.Alto);                 // mantiene la proporción 1000x600
        Assert.Equal("image/jpeg", procesada.ContentType);
        Assert.InRange(procesada.Datos.Length, 1, ProductoImagen.MaximoBytes);
    }

    [Fact]
    public void El_procesador_no_agranda_una_imagen_pequena()
    {
        var procesada = new ProcesadorImagenGdi().Redimensionar(Png(120, 90), 400);

        Assert.Equal((120, 90), (procesada.Ancho, procesada.Alto));
    }

    [Fact]
    public void El_procesador_rechaza_lo_que_no_es_imagen()
    {
        Assert.Throws<DominioException>(() => new ProcesadorImagenGdi().Redimensionar([1, 2, 3, 4], 400));
    }

    private async Task<Guid> CrearProductoAsync(string codigo)
    {
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        return await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, TasaItbis.General, 0,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, 100m, null)]), CancellationToken.None));
    }

    private Task<ProductoResumenDto?> BuscarAsync(string codigo) =>
        servidor.EjecutarAsync<IProductoService, ProductoResumenDto?>(async s =>
            (await s.BuscarAsync(new FiltroProductosDto(codigo), CancellationToken.None)).Elementos.SingleOrDefault(p => p.Codigo == codigo));

    [Fact]
    public async Task Subir_poner_y_quitar_la_imagen_de_un_producto()
    {
        var id = await CrearProductoAsync("IMG-SRV");

        // Sube un archivo grande: el servicio lo redimensiona antes de guardarlo.
        await servidor.EjecutarAsync<IProductoImagenService>(s => s.EstablecerDesdeArchivoAsync(id, Png(1200, 1200), CancellationToken.None));
        var guardada = await servidor.EjecutarAsync<IProductoImagenService, ImagenProductoDto?>(s => s.ObtenerAsync(id, CancellationToken.None));
        Assert.NotNull(guardada);
        Assert.Equal((400, 400), (guardada.Ancho, guardada.Alto));
        Assert.Equal("image/jpeg", guardada.ContentType);
        Assert.InRange(guardada.Datos.Length, 1, ProductoImagen.MaximoBytes);

        // Reemplazar deja una sola imagen con las dimensiones nuevas.
        await servidor.EjecutarAsync<IProductoImagenService>(s => s.EstablecerDesdeArchivoAsync(id, Png(800, 400), CancellationToken.None));
        var reemplazada = await servidor.EjecutarAsync<IProductoImagenService, ImagenProductoDto?>(s => s.ObtenerAsync(id, CancellationToken.None));
        Assert.Equal((400, 200), (reemplazada!.Ancho, reemplazada.Alto));

        // Quitar la deja sin imagen.
        await servidor.EjecutarAsync<IProductoImagenService>(s => s.QuitarAsync(id, CancellationToken.None));
        Assert.Null(await servidor.EjecutarAsync<IProductoImagenService, ImagenProductoDto?>(s => s.ObtenerAsync(id, CancellationToken.None)));
    }

    [Fact]
    public async Task El_listado_marca_el_producto_con_imagen_y_el_endpoint_la_sirve()
    {
        var id = await CrearProductoAsync("IMG-LIST");
        var cliente = await servidor.CrearClienteAdminAsync();

        // Sin imagen: el listado no lo marca y el endpoint responde 404.
        Assert.False((await BuscarAsync("IMG-LIST"))!.TieneImagen);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/admin/productos/{id}/imagen")).StatusCode);

        await servidor.EjecutarAsync<IProductoImagenService>(s => s.EstablecerDesdeArchivoAsync(id, Png(500, 500), CancellationToken.None));

        // Con imagen: el listado lo marca y el endpoint la sirve como JPEG.
        Assert.True((await BuscarAsync("IMG-LIST"))!.TieneImagen);
        var respuesta = await cliente.GetAsync($"/admin/productos/{id}/imagen");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("image/jpeg", respuesta.Content.Headers.ContentType!.MediaType);
        Assert.True((await respuesta.Content.ReadAsByteArrayAsync()).Length > 0);

        // Al quitarla, el endpoint vuelve a 404.
        await servidor.EjecutarAsync<IProductoImagenService>(s => s.QuitarAsync(id, CancellationToken.None));
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/admin/productos/{id}/imagen")).StatusCode);
    }
}
