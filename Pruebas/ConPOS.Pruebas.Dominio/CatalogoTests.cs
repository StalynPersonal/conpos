using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Pruebas.Dominio;

public sealed class CatalogoTests
{
    private static readonly Guid Und = Guid.CreateVersion7();
    private static readonly Guid Caja = Guid.CreateVersion7();
    private static readonly Guid Detalle = Guid.CreateVersion7();
    private static readonly Guid Contratistas = Guid.CreateVersion7();

    /// <summary>Clavo: UND base, CAJA de 50; detalle 10.00, desde 50 a 8.50 (mayorista); contratistas 9.00.</summary>
    private static Producto Clavo(TasaItbis tasa = TasaItbis.General)
    {
        var producto = new Producto("clv-3", "7460000000011", "Clavo 3\"", null, Guid.NewGuid(), null, Und, tasa, 100);
        producto.ReemplazarConversiones([new DatosConversion(Caja, 50, "7460000000028")]);
        producto.ReemplazarPrecios(
        [
            new DatosPrecio(Detalle, 0, 10.00m, null),
            new DatosPrecio(Detalle, 50, 8.50m, "Mayorista"),
            new DatosPrecio(Contratistas, 0, 9.00m, null),
        ], Detalle);
        return producto;
    }

    [Fact]
    public void El_codigo_se_guarda_en_mayusculas()
    {
        Assert.Equal("CLV-3", Clavo().Codigo);
    }

    [Fact]
    public void Precio_de_detalle_para_pocas_unidades()
    {
        var r = CalculadoraPrecio.Calcular(Clavo(), 3, Und, unidadPermiteDecimales: false, Detalle);

        Assert.Equal(10.00m, r.PrecioUnidadVendida);
        Assert.Equal(30.00m, r.Total);
        Assert.False(r.EsPrecioPorVolumen);
    }

    [Fact]
    public void Precio_por_fuera_suma_el_itbis_sobre_la_base()
    {
        // Empresa con "precio sin ITBIS": 10.00 es la base; el ITBIS (18%) se suma encima.
        var r = CalculadoraPrecio.Calcular(Clavo(), 3, Und, false, Detalle, precioIncluyeItbis: false);

        Assert.Equal(11.80m, r.PrecioUnidadVendida); // 10.00 + 18%
        Assert.Equal(35.40m, r.Total);               // 3 × 11.80
        Assert.Equal(30.00m, r.BaseImponible);       // 3 × 10.00 base
        Assert.Equal(5.40m, r.Itbis);                // 18% de 30.00
    }

    [Fact]
    public void Precio_por_fuera_en_cantidad_no_arrastra_el_redondeo_del_precio_unitario()
    {
        // 0.85 + 18% = 1.003: redondear el unitario a 1.00 y multiplicar por 1,000 cobraba RD$3 de menos.
        var arandela = new Producto("ara-1", null, "Arandela", null, Guid.NewGuid(), null, Und, TasaItbis.General, 100);
        arandela.ReemplazarPrecios([new DatosPrecio(Detalle, 0, 0.85m, null)], Detalle);

        var r = CalculadoraPrecio.Calcular(arandela, 1000, Und, false, Detalle, precioIncluyeItbis: false);

        Assert.Equal(1003.00m, r.Total);
        Assert.Equal(850.00m, r.BaseImponible);
        Assert.Equal(153.00m, r.Itbis);
    }

    [Fact]
    public void Precio_por_fuera_de_un_producto_exento_no_agrega_itbis()
    {
        var r = CalculadoraPrecio.Calcular(Clavo(TasaItbis.Exento), 3, Und, false, Detalle, precioIncluyeItbis: false);

        Assert.Equal(10.00m, r.PrecioUnidadVendida);
        Assert.Equal(30.00m, r.Total);
        Assert.Equal(0m, r.Itbis);
    }

    [Fact]
    public void Desde_la_cantidad_minima_aplica_el_precio_por_volumen()
    {
        var r = CalculadoraPrecio.Calcular(Clavo(), 60, Und, false, Detalle);

        Assert.Equal(8.50m, r.PrecioUnidadVendida);
        Assert.Equal(510.00m, r.Total);
        Assert.Equal("Mayorista", r.Etiqueta);
        Assert.True(r.EsPrecioPorVolumen);
    }

    [Fact]
    public void Vender_por_caja_convierte_a_unidad_base_y_aplica_volumen()
    {
        // 2 cajas = 100 UND → escalón de 50 → 8.50 × 50 = 425.00 por caja.
        var r = CalculadoraPrecio.Calcular(Clavo(), 2, Caja, false, Detalle);

        Assert.Equal(100m, r.CantidadBase);
        Assert.Equal(425.00m, r.PrecioUnidadVendida);
        Assert.Equal(850.00m, r.Total);
    }

    [Fact]
    public void La_lista_del_cliente_tiene_prioridad_y_si_no_tiene_precio_se_usa_detalle()
    {
        var conLista = CalculadoraPrecio.Calcular(Clavo(), 3, Und, false, Detalle, Contratistas);
        Assert.Equal(9.00m, conLista.PrecioUnidadVendida);
        Assert.Equal(Contratistas, conLista.ListaPrecioId);

        var listaSinPrecio = CalculadoraPrecio.Calcular(Clavo(), 3, Und, false, Detalle, Guid.CreateVersion7());
        Assert.Equal(10.00m, listaSinPrecio.PrecioUnidadVendida);
        Assert.Equal(Detalle, listaSinPrecio.ListaPrecioId);
    }

    [Fact]
    public void Las_fracciones_solo_se_aceptan_si_la_unidad_lo_permite()
    {
        var cable = new Producto("CAB-12", null, "Cable THHN #12", null, Guid.NewGuid(), null, Und, TasaItbis.General, 0);
        cable.ReemplazarPrecios([new DatosPrecio(Detalle, 0, 38.00m, null)], Detalle);

        var r = CalculadoraPrecio.Calcular(cable, 25.5m, Und, unidadPermiteDecimales: true, Detalle);
        Assert.Equal(969.00m, r.Total);

        var error = Assert.Throws<DominioException>(() => CalculadoraPrecio.Calcular(cable, 25.5m, Und, unidadPermiteDecimales: false, Detalle));
        Assert.Contains("fracciones", error.Message);
    }

    [Theory]
    [InlineData(TasaItbis.General, 7489.00, 6346.61, 1142.39)]
    [InlineData(TasaItbis.Reducida, 116.00, 100.00, 16.00)]
    [InlineData(TasaItbis.Exento, 250.00, 250.00, 0.00)]
    public void Desglosa_el_itbis_incluido_en_el_precio(TasaItbis tasa, decimal total, decimal baseEsperada, decimal itbisEsperado)
    {
        var (baseImponible, itbis) = Itbis.Desglosar(total, tasa);

        Assert.Equal(baseEsperada, baseImponible);
        Assert.Equal(itbisEsperado, itbis);
        Assert.Equal(total, baseImponible + itbis);
    }

    [Fact]
    public void Un_producto_sin_precio_base_en_la_lista_predeterminada_se_rechaza()
    {
        var producto = new Producto("X", null, "X", null, Guid.NewGuid(), null, Und, TasaItbis.General, 0);

        var error = Assert.Throws<DominioException>(() =>
            producto.ReemplazarPrecios([new DatosPrecio(Detalle, 10, 5m, null)], Detalle));
        Assert.Contains("desde cantidad 0", error.Message);
    }

    [Fact]
    public void Reemplazar_precios_actualiza_agrega_y_elimina_logicamente()
    {
        var producto = Clavo();
        var mayorista = producto.PreciosVigentes().Single(p => p.CantidadMinima == 50);

        producto.ReemplazarPrecios(
        [
            new DatosPrecio(Detalle, 0, 11.00m, null),
            new DatosPrecio(Detalle, 100, 8.00m, "Volumen"),
        ], Detalle);

        Assert.True(mayorista.Eliminado);
        Assert.Equal(11.00m, producto.PreciosVigentes().Single(p => p.CantidadMinima == 0).Precio);
        Assert.Contains(producto.PreciosVigentes(), p => p is { CantidadMinima: 100, Precio: 8.00m });
        Assert.DoesNotContain(producto.PreciosVigentes(), p => p.ListaPrecioId == Contratistas);
    }

    [Fact]
    public void Las_conversiones_validan_unidad_base_y_repetidas()
    {
        var producto = Clavo();

        Assert.Throws<DominioException>(() => producto.ReemplazarConversiones([new DatosConversion(Und, 10, null)]));
        Assert.Throws<DominioException>(() => producto.ReemplazarConversiones([new DatosConversion(Caja, 10, null), new DatosConversion(Caja, 20, null)]));
        Assert.Throws<DominioException>(() => producto.ReemplazarConversiones([new DatosConversion(Caja, 0, null)]));
        Assert.Throws<DominioException>(() => producto.FactorDe(Guid.CreateVersion7()));
    }

    [Theory]
    [InlineData("und", "UND")]
    [InlineData(" Caja ", "CAJA")]
    public void El_codigo_de_unidad_se_normaliza(string codigo, string esperado)
    {
        Assert.Equal(esperado, new Unidad(codigo, "x", false).Codigo);
    }

    [Fact]
    public void La_lista_predeterminada_no_se_puede_desactivar()
    {
        Assert.Throws<DominioException>(() => new ListaPrecio("Detalle", esPredeterminada: true).CambiarEstado(false));
    }
}
