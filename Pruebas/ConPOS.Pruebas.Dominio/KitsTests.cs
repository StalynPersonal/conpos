using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Pruebas.Dominio;

/// <summary>Kits (fase 16): componentes, Id determinístico de sus movimientos y existencia que alcanza.</summary>
public sealed class KitsTests
{
    private static Producto Producto(string codigo) =>
        new(codigo, null, $"Producto {codigo}", null, Guid.CreateVersion7(), null, Guid.CreateVersion7(), TasaItbis.General, 0);

    [Fact]
    public void Definir_componentes_lo_convierte_en_kit_y_quitarlos_lo_deja_de_ser()
    {
        var kit = Producto("KIT-1");
        var tubo = Guid.CreateVersion7();
        var codo = Guid.CreateVersion7();

        kit.DefinirComponentes([new DatosComponente(tubo, 2), new DatosComponente(codo, 4)]);
        Assert.True(kit.EsKit);
        Assert.Equal([2m, 4m], kit.ComponentesVigentes().OrderBy(c => c.Cantidad).Select(c => c.Cantidad));

        // Cambiar la cantidad actualiza el mismo componente; quitar uno lo marca eliminado (la caja se entera).
        var idTubo = kit.ComponentesVigentes().Single(c => c.ComponenteId == tubo).Id;
        kit.DefinirComponentes([new DatosComponente(tubo, 3)]);
        Assert.Equal((idTubo, 3m), (kit.ComponentesVigentes().Single().Id, kit.ComponentesVigentes().Single().Cantidad));
        Assert.True(kit.Componentes.Single(c => c.ComponenteId == codo).Eliminado);

        kit.DefinirComponentes([]);
        Assert.False(kit.EsKit);
        Assert.Empty(kit.ComponentesVigentes());
    }

    [Fact]
    public void Un_kit_no_se_contiene_a_si_mismo_ni_repite_componentes_ni_lleva_cantidades_en_cero()
    {
        var kit = Producto("KIT-2");
        var tubo = Guid.CreateVersion7();

        Assert.Throws<DominioException>(() => kit.DefinirComponentes([new DatosComponente(kit.Id, 1)]));
        Assert.Throws<DominioException>(() => kit.DefinirComponentes([new DatosComponente(tubo, 1), new DatosComponente(tubo, 2)]));
        Assert.Throws<DominioException>(() => kit.DefinirComponentes([new DatosComponente(tubo, 0)]));
        Assert.False(kit.EsKit);
    }

    [Fact]
    public void El_id_del_movimiento_de_cada_componente_es_el_mismo_en_la_caja_y_el_servidor_y_distinto_por_componente()
    {
        var linea = Guid.CreateVersion7();
        var tubo = Guid.CreateVersion7();
        var codo = Guid.CreateVersion7();

        Assert.Equal(InventarioKits.IdMovimiento(linea, tubo), InventarioKits.IdMovimiento(linea, tubo));
        Assert.NotEqual(InventarioKits.IdMovimiento(linea, tubo), InventarioKits.IdMovimiento(linea, codo));
        Assert.NotEqual(InventarioKits.IdMovimiento(linea, tubo), InventarioKits.IdMovimiento(tubo, linea));
        Assert.NotEqual(linea, InventarioKits.IdMovimiento(linea, tubo));
        Assert.Equal(8, InventarioKits.IdMovimiento(linea, tubo).Version);
    }

    [Theory]
    [InlineData(10, 21, 5)]    // tubos alcanzan para 5 (10 / 2), codos para 5 (21 / 4 = 5.25)
    [InlineData(10, 3, 0)]     // faltan codos
    [InlineData(-2, 40, -1)]   // existencia negativa de un componente: el kit también queda en negativo
    public void La_existencia_del_kit_es_la_que_alcanza_con_sus_componentes(decimal tubos, decimal codos, decimal esperado) =>
        Assert.Equal(esperado, InventarioKits.Disponible([(tubos, 2m), (codos, 4m)]));
}
