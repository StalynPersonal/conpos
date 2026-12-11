using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Imagen del producto de punta a punta: se gestiona en el servidor, baja a la caja y vive en una tabla con su
/// propia versión. El punto clave: cambiar la imagen no reenvía el producto, y cambiar el producto no reenvía la
/// imagen (cada uno lleva su ChangeVersion). Quitarla en el servidor la elimina en la caja.
/// </summary>
public sealed class ImagenProductoCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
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

    private static byte[] Png(byte relleno) => [.. Enumerable.Repeat(relleno, 1024)];

    private Task EstablecerImagenAsync(Guid producto, byte[] datos, int ancho, int alto) =>
        servidor.EjecutarAsync<IProductoImagenService>(s => s.EstablecerAsync(producto, datos, "image/png", ancho, alto, CancellationToken.None));

    private async Task<long> VersionProductoAsync(Guid producto)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Productos.Where(p => p.Id == producto).Select(p => p.ChangeVersion).SingleAsync();
    }

    private async Task<ProductoImagen?> ImagenEnCajaAsync(CajaConectada caja, Guid producto)
    {
        await using var db = await caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        return await db.ProductoImagenes.AsNoTracking().FirstOrDefaultAsync(i => i.ProductoId == producto);
    }

    private async Task RenombrarProductoAsync(Guid producto, string codigo, string nombre)
    {
        var detalle = (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(producto, CancellationToken.None)))!;
        var lista = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None)))
            .Single(l => l.EsPredeterminada).Id;
        await servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(producto, new GuardarProductoDto(
            codigo, null, nombre, null, detalle.CategoriaId, null, detalle.UnidadBaseId, TasaItbis.General, 0,
            [], [new PrecioDto(lista, 0, 100m, null)]), CancellationToken.None));
    }

    [Fact]
    public async Task La_imagen_baja_a_la_caja_y_su_version_es_independiente_del_producto()
    {
        var (producto, _) = await Entorno.ProductoAsync("IMG-1", precio: 100m, cantidad: 10);
        var original = Png(0x11);
        await EstablecerImagenAsync(producto, original, ancho: 400, alto: 300);

        // La caja se registra y sincroniza: recibe la imagen en su tabla local.
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var enCaja = await ImagenEnCajaAsync(caja, producto);
        Assert.NotNull(enCaja);
        Assert.Equal(original, enCaja.Datos);
        Assert.Equal("image/png", enCaja.ContentType);
        Assert.Equal((400, 300), (enCaja.Ancho, enCaja.Alto));
        Assert.False(enCaja.Eliminado);
        var versionImagen = enCaja.ChangeVersion;
        var versionProducto = await VersionProductoAsync(producto);

        // Cambiar SOLO el producto no toca la imagen: tras sincronizar, la imagen en la caja sigue igual (misma versión).
        await RenombrarProductoAsync(producto, "IMG-1", "Producto IMG-1 renombrado");
        Assert.True(await VersionProductoAsync(producto) > versionProducto);   // el producto sí subió de versión
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        var trasCambiarProducto = (await ImagenEnCajaAsync(caja, producto))!;
        Assert.Equal(versionImagen, trasCambiarProducto.ChangeVersion);
        Assert.Equal(original, trasCambiarProducto.Datos);

        // Cambiar SOLO la imagen no toca el producto: la caja recibe los bytes nuevos y el producto conserva su versión.
        var versionProductoAntes = await VersionProductoAsync(producto);
        var reemplazo = Png(0x22);
        await EstablecerImagenAsync(producto, reemplazo, ancho: 200, alto: 200);
        Assert.Equal(versionProductoAntes, await VersionProductoAsync(producto));   // el producto NO subió de versión
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        var trasCambiarImagen = (await ImagenEnCajaAsync(caja, producto))!;
        Assert.Equal(reemplazo, trasCambiarImagen.Datos);
        Assert.Equal((200, 200), (trasCambiarImagen.Ancho, trasCambiarImagen.Alto));
        Assert.True(trasCambiarImagen.ChangeVersion > versionImagen);

        // Quitarla en el servidor la elimina en la caja (borrado lógico) y el servicio del panel ya no la devuelve.
        await servidor.EjecutarAsync<IProductoImagenService>(s => s.QuitarAsync(producto, CancellationToken.None));
        Assert.Null(await servidor.EjecutarAsync<IProductoImagenService, ImagenProductoDto?>(s => s.ObtenerAsync(producto, CancellationToken.None)));
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        var tombstone = (await ImagenEnCajaAsync(caja, producto))!;
        Assert.True(tombstone.Eliminado);
    }

    [Fact]
    public async Task La_pantalla_tactil_lista_los_productos_con_imagen_categoria_y_busqueda()
    {
        var (conImagen, _) = await Entorno.ProductoAsync("TAC-IMG", precio: 125m, cantidad: 5);
        await Entorno.ProductoAsync("TAC-SIN", precio: 75m, cantidad: 5);
        await EstablecerImagenAsync(conImagen, Png(0x33), ancho: 300, alto: 200);
        var categoriaId = (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(conImagen, CancellationToken.None)))!.CategoriaId;

        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var catalogo = caja.Obtener<ICatalogoLocal>();

        // Mosaicos: el que tiene imagen trae su data URL y su precio; el otro, sin imagen.
        var tiles = await catalogo.ListarParaTactilAsync(null, null, 100, CancellationToken.None);
        var conImg = tiles.Single(t => t.Codigo == "TAC-IMG");
        Assert.StartsWith("data:image/png;base64,", conImg.ImagenUrl);
        Assert.Equal(125m, conImg.PrecioDetalle);
        Assert.Null(tiles.Single(t => t.Codigo == "TAC-SIN").ImagenUrl);

        // Las categorías existen y filtrar por la del producto lo incluye.
        var categorias = await catalogo.ListarCategoriasAsync(CancellationToken.None);
        Assert.Contains(categorias, c => c.Id == categoriaId);
        var deCategoria = await catalogo.ListarParaTactilAsync(null, categoriaId, 100, CancellationToken.None);
        Assert.Contains(deCategoria, t => t.Codigo == "TAC-IMG");

        // La búsqueda por texto acota a un producto.
        var buscados = await catalogo.ListarParaTactilAsync("TAC-IMG", null, 100, CancellationToken.None);
        Assert.Equal("TAC-IMG", Assert.Single(buscados).Codigo);
    }
}
