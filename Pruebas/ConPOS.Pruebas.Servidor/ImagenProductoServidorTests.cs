using System.Drawing;
using System.Drawing.Imaging;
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

    [Fact]
    public async Task Subir_poner_y_quitar_la_imagen_de_un_producto()
    {
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var id = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            "IMG-SRV", null, "Producto con imagen", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, TasaItbis.General, 0,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, 100m, null)]), CancellationToken.None));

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
}
