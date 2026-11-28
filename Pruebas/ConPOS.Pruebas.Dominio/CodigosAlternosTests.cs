using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Pruebas.Dominio;

/// <summary>Códigos de barras alternos: varios códigos para la misma unidad del mismo producto.</summary>
public sealed class CodigosAlternosTests
{
    private static Producto Ron() =>
        new("RON-BRU", "7460000000101", "Ron añejo 700 ml", null, Guid.CreateVersion7(), null, Guid.CreateVersion7(), TasaItbis.General, 0);

    private static IReadOnlyList<string> Vigentes(Producto p) => p.CodigosAlternosVigentes().Select(c => c.Codigo).Order(StringComparer.Ordinal).ToList();

    [Fact]
    public void Deja_exactamente_los_indicados_y_conserva_el_registro_de_los_que_siguen()
    {
        var ron = Ron();
        ron.ReemplazarCodigosAlternos(["  7460000000102 ", "", null, "0012345678905"]);
        Assert.Equal(["0012345678905", "7460000000102"], Vigentes(ron));
        var registro = ron.CodigosAlternosVigentes().Single(c => c.Codigo == "7460000000102");

        ron.ReemplazarCodigosAlternos(["7460000000102", "7460000000103"]);

        Assert.Equal(["7460000000102", "7460000000103"], Vigentes(ron));
        Assert.Same(registro, ron.CodigosAlternosVigentes().Single(c => c.Codigo == "7460000000102"));   // no se borra y se vuelve a crear
        Assert.True(ron.CodigosAlternos.Single(c => c.Codigo == "0012345678905").Eliminado);              // la caja se entera del borrado

        ron.ReemplazarCodigosAlternos([]);
        Assert.Empty(Vigentes(ron));
    }

    [Fact]
    public void Rechaza_repetidos_el_principal_y_mas_del_maximo()
    {
        var ron = Ron();

        Assert.Contains("repetido", Assert.Throws<DominioException>(() => ron.ReemplazarCodigosAlternos(["111", "111"])).Message);
        Assert.Contains("principal", Assert.Throws<DominioException>(() => ron.ReemplazarCodigosAlternos(["7460000000101"])).Message);
        Assert.Throws<DominioException>(() => ron.ReemplazarCodigosAlternos(Enumerable.Range(1, CodigoBarrasAlterno.Maximo + 1).Select(i => $"C{i}")));
        Assert.Throws<DominioException>(() => ron.ReemplazarCodigosAlternos([new string('9', 51)]));
        Assert.Empty(Vigentes(ron));   // nada a medias
    }
}
