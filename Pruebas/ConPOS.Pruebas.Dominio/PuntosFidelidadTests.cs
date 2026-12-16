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

    [Theory]
    [InlineData(50, 5)]
    [InlineData(100, 10)]
    [InlineData(55, null)]
    [InlineData(0, null)]
    public void El_monto_canjeado_debe_ser_de_puntos_enteros(decimal monto, int? esperado) =>
        Assert.Equal(esperado, (UnoPorMil with { ValorPunto = 10m }).PuntosDeMonto(monto));

    [Fact]
    public void El_canje_respeta_el_minimo_y_el_saldo()
    {
        Assert.Null(UnoPorMil.MotivoNoCanje(10, 45));
        Assert.Contains("mínimo", UnoPorMil.MotivoNoCanje(9, 45));
        Assert.Contains("45", UnoPorMil.MotivoNoCanje(46, 45));
        Assert.NotNull((UnoPorMil with { Activo = false }).MotivoNoCanje(10, 45));
    }

    [Fact]
    public void Vence_lo_ganado_antes_del_corte_que_no_se_gasto()
    {
        // Ganó 30 (20 hace más de 12 meses, 5 por vencer); canjeó 8: se gastan primero los viejos → vencen 12.
        var t = new TotalesPuntos(Ganados: 30, Canjeados: 8, Descontados: 0, GanadosAntesDelCorte: 20, GanadosAntesDelAviso: 25);
        Assert.Equal((12, 5, 10), (t.Vencidos, t.PorVencer, t.Saldo));

        // Si gastó más de lo viejo, no vence nada.
        var gastado = t with { Canjeados = 22 };
        Assert.Equal((0, 3, 8), (gastado.Vencidos, gastado.PorVencer, gastado.Saldo));

        // Sin vencimiento el saldo es lo neto.
        Assert.Equal(22, new TotalesPuntos(30, 8, 0).Saldo);
    }

    [Fact]
    public void El_corte_de_vencimiento_depende_de_los_meses()
    {
        var ahora = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        Assert.Null(UnoPorMil.CorteVencimiento(ahora));
        var conVencimiento = UnoPorMil with { MesesVencimiento = 12 };
        Assert.Equal(ahora.AddYears(-1), conVencimiento.CorteVencimiento(ahora));
        Assert.Equal(ahora.AddYears(-1).AddDays(30), conVencimiento.CorteAviso(ahora));
        Assert.Null((conVencimiento with { Activo = false }).CorteVencimiento(ahora));
    }

    [Fact]
    public void La_devolucion_quita_la_parte_devuelta_sin_pasar_de_lo_ganado()
    {
        // Ganó 7 puntos con 1,000 que acumulan: tres devoluciones parciales quitan en total exactamente 7.
        var primera = ProgramaPuntos.PuntosADescontar(7, 1000m, 0m, 300m);
        var segunda = ProgramaPuntos.PuntosADescontar(7, 1000m, 300m, 300m);
        var tercera = ProgramaPuntos.PuntosADescontar(7, 1000m, 600m, 400m);
        Assert.Equal((2, 2, 3), (primera, segunda, tercera));
        Assert.Equal(0, ProgramaPuntos.PuntosADescontar(0, 1000m, 0m, 1000m));
        Assert.Equal(0, ProgramaPuntos.PuntosADescontar(7, 1000m, 1000m, 100m));
    }
}
