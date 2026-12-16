using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Pruebas.Dominio;

public sealed class PuntosFidelidadTests
{
    private static readonly ProgramaPuntos UnoPorMil = new(true, 1000m, 1, 10m, 10, 0);

    [Theory]
    [InlineData(999.99, 0)]
    [InlineData(1000, 1)]
    [InlineData(2599.50, 2)]
    [InlineData(0, 0)]
    [InlineData(-500, 0)]
    public void Gana_un_punto_por_cada_mil_sin_fracciones(decimal monto, int esperado) =>
        Assert.Equal(esperado, UnoPorMil.Calcular(monto));

    [Fact]
    public void Gana_los_puntos_configurados_por_monto() =>
        Assert.Equal(15, (UnoPorMil with { PuntosPorMonto = 5 }).Calcular(3500m));

    [Fact]
    public void Inactivo_no_gana_puntos() =>
        Assert.Equal(0, (UnoPorMil with { Activo = false }).Calcular(50_000m));

    [Fact]
    public void El_valor_es_puntos_por_valor_del_punto()
    {
        Assert.Equal(450m, UnoPorMil.Valor(45));
        Assert.Equal(0m, UnoPorMil.Valor(-3));
    }

    [Theory]
    [InlineData(500, 1000, 0.5)]
    [InlineData(1000, 1000, 1)]
    [InlineData(0, 1000, 0)]
    [InlineData(100, 0, 0)]
    [InlineData(1, 3, 0.3333)]
    public void Proporcion_de_lo_que_acumula(decimal acumula, decimal total, decimal esperado) =>
        Assert.Equal(esperado, ProgramaPuntos.Proporcion(acumula, total));

    [Fact]
    public void Valida_la_configuracion()
    {
        UnoPorMil.Validar();
        Assert.Throws<DominioException>(() => (UnoPorMil with { MontoPorPunto = 0 }).Validar());
        Assert.Throws<DominioException>(() => (UnoPorMil with { PuntosPorMonto = 0 }).Validar());
        Assert.Throws<DominioException>(() => (UnoPorMil with { ValorPunto = -1 }).Validar());
        Assert.Throws<DominioException>(() => (UnoPorMil with { MesesVencimiento = 121 }).Validar());
    }
}
