using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Pruebas.Dominio;

/// <summary>Imagen del producto: validaciones, borrado lógico y reactivación.</summary>
public sealed class ImagenProductoTests
{
    private static ProductoImagen Imagen() => new(Guid.CreateVersion7(), [1, 2, 3, 4], "image/jpeg", 400, 400);

    [Fact]
    public void Una_imagen_valida_se_crea_con_sus_datos()
    {
        var imagen = Imagen();
        Assert.Equal("image/jpeg", imagen.ContentType);
        Assert.Equal(400, imagen.Ancho);
        Assert.False(imagen.Eliminado);
        Assert.Equal(4, imagen.Datos.Length);
    }

    [Fact]
    public void Rechaza_imagen_vacia_formato_no_permitido_y_muy_grande()
    {
        var producto = Guid.CreateVersion7();
        Assert.Throws<DominioException>(() => new ProductoImagen(producto, [], "image/jpeg", 400, 400));
        Assert.Throws<DominioException>(() => new ProductoImagen(producto, [1], "image/gif", 400, 400));
        Assert.Throws<DominioException>(() => new ProductoImagen(producto, new byte[ProductoImagen.MaximoBytes + 1], "image/png", 400, 400));
        Assert.Throws<DominioException>(() => new ProductoImagen(producto, [1], "image/jpeg", 0, 400));
    }

    [Fact]
    public void Quitar_marca_eliminado_y_reemplazar_la_reactiva()
    {
        var imagen = Imagen();
        imagen.Quitar();
        Assert.True(imagen.Eliminado);

        imagen.Reemplazar([9, 9], "image/webp", 300, 300);
        Assert.False(imagen.Eliminado);
        Assert.Equal("image/webp", imagen.ContentType);
        Assert.Equal(300, imagen.Alto);
    }
}
