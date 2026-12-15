using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Pruebas.Dominio;

public sealed class SecuenciasNcfTests
{
    private static readonly DateOnly Hoy = new(2026, 11, 20);
    private static readonly DateOnly FinDeAnio = new(2027, 12, 31);

    private static RangoSecuencia Rango(long desde = 1, long hasta = 1000, TipoComprobanteFiscal tipo = TipoComprobanteFiscal.Consumo) =>
        new(tipo, desde, hasta, FinDeAnio, Hoy);

    private static AsignacionSecuencia Asignar(RangoSecuencia rango, long cantidad)
    {
        var (desde, hasta) = rango.Tomar(cantidad, Hoy);
        return new AsignacionSecuencia(Guid.CreateVersion7(), rango, Guid.CreateVersion7(), desde, hasta, DateTimeOffset.UtcNow);
    }

    [Fact]
    public void El_rango_reparte_bloques_contiguos_sin_repetir_y_el_ultimo_puede_ser_menor()
    {
        var rango = Rango(1, 250);

        Assert.Equal((1L, 100L), rango.Tomar(100, Hoy));
        Assert.Equal((101L, 200L), rango.Tomar(100, Hoy));
        Assert.Equal((201L, 250L), rango.Tomar(100, Hoy));   // solo quedaban 50
        Assert.Equal(0, rango.Disponibles);
        Assert.Equal(250, rango.Asignadas);
        Assert.Throws<DominioException>(() => rango.Tomar(1, Hoy));
    }

    [Fact]
    public void Los_tramos_libres_son_los_huecos_entre_lo_asignado_y_lo_anulado()
    {
        // Ocupados desordenados y solapados entre sí (un bloque y una anulación dentro de él).
        var ocupados = new[] { (41L, 60L), (1L, 10L), (45L, 50L), (95L, 120L) };

        Assert.Equal(new[] { (11L, 40L), (61L, 94L) }, TramosLibres.Calcular(1, 100, ocupados));
        Assert.Equal(64, TramosLibres.Contar(1, 100, ocupados));
        Assert.Equal(new[] { (1L, 100L) }, TramosLibres.Calcular(1, 100, []));
        Assert.Empty(TramosLibres.Calcular(1, 100, [(1L, 100L)]));
    }

    [Fact]
    public void Lo_que_toma_el_panel_cuenta_como_ocupado_solo_en_sus_tipos()
    {
        Assert.Equal([TipoComprobanteFiscal.NotaDebito, TipoComprobanteFiscal.Compras, TipoComprobanteFiscal.GastosMenores], TiposConSecuencia.DelPanel);
        Assert.DoesNotContain(TiposConSecuencia.DeCaja, TiposConSecuencia.EmiteElPanel);

        var gastos = Rango(1, 100, TipoComprobanteFiscal.GastosMenores);
        Assert.Null(gastos.TomadoPorElPanel);
        gastos.Tomar(1, Hoy);
        gastos.Tomar(1, Hoy);
        Assert.Equal((1L, 2L), gastos.TomadoPorElPanel);

        // En un tipo de caja, el puntero no cuenta: ahí mandan los bloques asignados.
        var consumo = Rango(1, 100);
        consumo.Tomar(10, Hoy);
        Assert.Null(consumo.TomadoPorElPanel);

        var ocupados = TramosLibres.OcupadosPorTipo([gastos, consumo], [], []);
        Assert.Equal(98, TramosLibres.Contar(1, 100, ocupados[TipoComprobanteFiscal.GastosMenores]));
        Assert.Equal(100, TramosLibres.Contar(1, 100, ocupados[TipoComprobanteFiscal.Consumo]));
        Assert.Equal(3, TramosLibres.Superpuestos(1, 10, [(9L, 20L), (1L, 1L)]));
    }

    [Fact]
    public void Corregir_un_rango_sin_usar_hacia_abajo_no_deja_numeros_como_emitidos()
    {
        var gastos = Rango(100, 200, TipoComprobanteFiscal.GastosMenores);
        gastos.Corregir(1, 200, FinDeAnio);
        Assert.Equal(1, gastos.SiguienteLibre);
        Assert.Null(gastos.TomadoPorElPanel);
        Assert.Equal(200, gastos.Disponibles);

        var consumo = Rango(100, 200);
        consumo.Corregir(1, 200, FinDeAnio);
        Assert.Equal(1, consumo.SiguienteLibre);

        // Con números ya emitidos en el panel no se puede bajar el inicio (quedarían como emitidos sin serlo).
        var usado = Rango(100, 200, TipoComprobanteFiscal.GastosMenores);
        usado.Tomar(1, Hoy);
        Assert.Throws<DominioException>(() => usado.Corregir(1, 200, FinDeAnio));
        usado.Corregir(100, 150, FinDeAnio);
        Assert.Equal((100L, 100L), usado.TomadoPorElPanel);
    }

    [Fact]
    public void Un_tramo_asignado_a_mano_saca_al_puntero_de_su_camino()
    {
        var rango = Rango(1, 1000);

        rango.ReservarHasta(300);                              // tramo a mano 201–300
        Assert.Equal((301L, 400L), rango.Tomar(100, Hoy));      // una caja sin actualizar nunca recibe 201–300
        rango.ReservarHasta(150);                              // un tramo anterior al puntero no lo mueve
        Assert.Equal((401L, 410L), rango.Tomar(10, Hoy));

        rango.CerrarPool();
        Assert.Throws<DominioException>(() => rango.Tomar(1, Hoy));
    }

    [Fact]
    public void Un_rango_vencido_no_asigna()
    {
        var rango = Rango();
        Assert.Throws<DominioException>(() => rango.Tomar(10, FinDeAnio.AddDays(1)));
        Assert.Equal((1L, 10L), rango.Tomar(10, FinDeAnio));   // el día del vencimiento todavía vale
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 5)]
    [InlineData(1, 10_000_000_000)]
    public void El_rango_valida_sus_limites(long desde, long hasta) =>
        Assert.Throws<DominioException>(() => Rango(desde, hasta));

    [Fact]
    public void El_rango_no_acepta_tipos_que_no_aplican_ni_vencimiento_pasado()
    {
        Assert.Throws<DominioException>(() => new RangoSecuencia(TipoComprobanteFiscal.Exportaciones, 1, 10, FinDeAnio, Hoy));
        Assert.Throws<DominioException>(() => new RangoSecuencia(TipoComprobanteFiscal.Consumo, 1, 10, Hoy.AddDays(-1), Hoy));
    }

    [Theory]
    [InlineData(1000, 2000, true)]
    [InlineData(500, 1000, true)]
    [InlineData(1, 1, true)]
    [InlineData(1001, 2000, false)]
    public void Detecta_rangos_solapados(long desde, long hasta, bool solapa) =>
        Assert.Equal(solapa, Rango(1, 1000).SeSolapaCon(desde, hasta));

    [Fact]
    public void La_asignacion_registra_el_uso_y_se_agota_al_usar_el_ultimo()
    {
        var asignacion = Asignar(Rango(1, 1000), 3);

        asignacion.RegistrarUso(1);
        asignacion.RegistrarUso(2);
        Assert.Equal(EstadoAsignacion.Activa, asignacion.Estado);
        Assert.Equal(1, asignacion.RestantesConocidas);

        asignacion.RegistrarUso(3);
        Assert.Equal(EstadoAsignacion.Agotada, asignacion.Estado);
        Assert.Equal(3, asignacion.Usadas);
        Assert.Throws<DominioException>(() => asignacion.RegistrarUso(4));
    }

    [Fact]
    public void El_consumo_que_informa_la_caja_nunca_retrocede()
    {
        var asignacion = Asignar(Rango(), 100);

        asignacion.ReportarConsumo(40);
        asignacion.ReportarConsumo(25);   // un latido viejo que llega tarde
        Assert.Equal(40, asignacion.UltimaReportada);
        Assert.Equal(60, asignacion.RestantesConocidas);

        asignacion.ReportarConsumo(5000);
        Assert.Equal(100, asignacion.UltimaReportada);
        Assert.Equal(EstadoAsignacion.Agotada, asignacion.Estado);
    }

    [Fact]
    public void Conciliar_separa_usadas_inciertas_y_libres_para_anular()
    {
        var asignacion = Asignar(Rango(), 100);   // 1–100
        foreach (var n in new long[] { 1, 2, 3, 5 })
        {
            asignacion.RegistrarUso(n);
        }

        asignacion.ReportarConsumo(8);   // la caja usó hasta el 8, pero solo llegaron 4 ventas
        Assert.Throws<DominioException>(() => asignacion.Conciliar("admin", DateTimeOffset.UtcNow));   // solo congeladas

        asignacion.Congelar();
        asignacion.Conciliar("admin", DateTimeOffset.UtcNow);

        Assert.Equal(EstadoAsignacion.Conciliada, asignacion.Estado);
        Assert.Equal(4, asignacion.Usadas);
        Assert.Equal(4, asignacion.Inciertas);    // 4, 6, 7 y 8: no se reutilizan nunca
        Assert.Equal(9, asignacion.AnularDesde);
        Assert.Equal(100, asignacion.AnularHasta);
        Assert.Equal(92, asignacion.LibresParaAnular);
        Assert.Throws<DominioException>(() => asignacion.RegistrarUso(9));
    }

    [Fact]
    public void Una_secuencia_usada_completa_no_deja_nada_para_anular()
    {
        var asignacion = Asignar(Rango(), 2);
        asignacion.RegistrarUso(1);
        asignacion.RegistrarUso(2);
        asignacion.Congelar();
        asignacion.Conciliar("admin", DateTimeOffset.UtcNow);

        Assert.Equal(0, asignacion.Inciertas);
        Assert.Null(asignacion.AnularDesde);
        Assert.Equal(0, asignacion.LibresParaAnular);
    }

    [Fact]
    public void Un_bloque_creado_a_mano_nace_inactivo_y_la_caja_no_lo_usa_hasta_activarlo()
    {
        var rango = Rango(1, 1000);
        var (desde, hasta) = rango.Tomar(50, Hoy);
        var asignacion = AsignacionSecuencia.Manual(Guid.CreateVersion7(), rango, Guid.CreateVersion7(), desde, hasta, DateTimeOffset.UtcNow);

        Assert.Equal(EstadoAsignacion.Inactiva, asignacion.Estado);
        Assert.Throws<DominioException>(() => asignacion.RegistrarUso(1));   // inactiva: la caja todavía no la tiene

        asignacion.Activar();
        Assert.Equal(EstadoAsignacion.Activa, asignacion.Estado);
        Assert.Throws<DominioException>(() => asignacion.Activar());   // ya no es inactiva
        asignacion.RegistrarUso(1);
        Assert.Equal(1, asignacion.Usadas);
    }

    [Fact]
    public void Devolver_regresa_al_pool_solo_la_cola_del_rango()
    {
        var rango = Rango(1, 1000);
        var (desde, hasta) = rango.Tomar(50, Hoy);   // 1–50, la cola
        Assert.Equal(950, rango.Disponibles);

        rango.Devolver(desde, hasta);
        Assert.Equal(1000, rango.Disponibles);
        Assert.Equal((1L, 50L), rango.Tomar(50, Hoy));   // vuelve a repartir los mismos números

        // Con un bloque posterior, el anterior ya no es la cola: no se puede devolver.
        rango.Tomar(50, Hoy);
        Assert.Throws<DominioException>(() => rango.Devolver(1, 50));
    }

    [Fact]
    public void Mover_restantes_recorta_la_cola_sin_usar_y_conserva_al_menos_una_en_el_origen()
    {
        var asignacion = Asignar(Rango(1, 1000), 500);   // 1–500, activa
        asignacion.RegistrarUso(1);
        asignacion.ReportarConsumo(200);   // usó hasta 200

        Assert.Equal(300, asignacion.RestantesConocidas);
        Assert.Throws<DominioException>(() => asignacion.RecortarRestantes(301));   // más de lo disponible

        var movido = asignacion.RecortarRestantes(300);
        Assert.Equal((201L, 500L), movido);
        Assert.Equal(200, asignacion.Hasta);
        Assert.Equal(0, asignacion.RestantesConocidas);
    }

    [Fact]
    public void Mover_restantes_no_puede_vaciar_el_bloque_de_origen()
    {
        var asignacion = Asignar(Rango(1, 1000), 50);   // 1–50, sin usar
        Assert.Equal(50, asignacion.RestantesConocidas);
        Assert.Throws<DominioException>(() => asignacion.RecortarRestantes(50));   // dejaría el origen vacío
        var movido = asignacion.RecortarRestantes(49);   // deja al menos una
        Assert.Equal((2L, 50L), movido);
        Assert.Equal(1, asignacion.Hasta);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(100, 150)]
    [InlineData(100, -1)]
    public void El_umbral_debe_ser_menor_que_la_cantidad(int cantidad, int umbral) =>
        Assert.Throws<DominioException>(() => new ParametroSecuencia(TipoComprobanteFiscal.Consumo, null, true, cantidad, umbral));

    [Fact]
    public void Por_defecto_se_reparten_E31_E32_y_E34()
    {
        Assert.True(ParametroSecuencia.Predeterminado(TipoComprobanteFiscal.Consumo).Habilitado);
        Assert.True(ParametroSecuencia.Predeterminado(TipoComprobanteFiscal.CreditoFiscal).Habilitado);
        Assert.True(ParametroSecuencia.Predeterminado(TipoComprobanteFiscal.NotaCredito).Habilitado);   // devoluciones (fase 10)
        Assert.False(ParametroSecuencia.Predeterminado(TipoComprobanteFiscal.Gubernamental).Habilitado);
        Assert.False(ParametroSecuencia.Predeterminado(TipoComprobanteFiscal.NotaDebito).Habilitado);
    }

    [Theory]
    [InlineData("E320000000123", TipoComprobanteFiscal.Consumo, 123)]
    [InlineData("E319999999999", TipoComprobanteFiscal.CreditoFiscal, 9_999_999_999)]
    public void Lee_el_tipo_y_la_secuencia_del_e_ncf(string encf, TipoComprobanteFiscal tipo, long secuencia)
    {
        Assert.True(NumeroENcf.TryLeer(encf, out var t, out var s));
        Assert.Equal(tipo, t);
        Assert.Equal(secuencia, s);
        Assert.Equal(encf, NumeroENcf.Formatear(t, s));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("E32000000012")]
    [InlineData("B320000000123")]
    [InlineData("E990000000123")]
    [InlineData("E320000000000")]
    public void Rechaza_e_ncf_invalidos(string? encf) => Assert.False(NumeroENcf.TryLeer(encf, out _, out _));

    [Fact]
    public void La_venta_solo_acepta_un_e_ncf_de_su_tipo_y_una_sola_vez()
    {
        var venta = Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, Guid.CreateVersion7(), 1, DateTimeOffset.UtcNow,
            Guid.CreateVersion7(), "cajero", ClienteVenta.Consumidor, TipoComprobanteFiscal.Consumo,
            [new DatosLineaVenta(Guid.CreateVersion7(), Guid.CreateVersion7(), "A", "Artículo", Guid.CreateVersion7(), "UND", 1, 1, 100, 100, 0,
                ConPOS.Comun.Dominio.Catalogo.TasaItbis.General, null, null)],
            [new DatosPago(MetodoPago.Efectivo, 100, null)]);

        Assert.Throws<DominioException>(() => venta.AsignarENcf("E310000000001", FinDeAnio));
        venta.AsignarENcf("E320000000001", FinDeAnio);
        Assert.Equal("E320000000001", venta.ENcf);
        Assert.Throws<DominioException>(() => venta.AsignarENcf("E320000000002", FinDeAnio));
    }

    [Fact]
    public void La_fecha_dominicana_cambia_a_las_ocho_de_la_noche_utc()
    {
        Assert.Equal(new DateOnly(2026, 11, 20), HoraDominicana.Fecha(new DateTimeOffset(2026, 11, 21, 3, 59, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026, 11, 21), HoraDominicana.Fecha(new DateTimeOffset(2026, 11, 21, 4, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Solo_E32_y_E34_no_llevan_vencimiento_de_secuencia()
    {
        Assert.False(TiposComprobante.LlevaVencimiento(TipoComprobanteFiscal.Consumo));
        Assert.False(TiposComprobante.LlevaVencimiento(TipoComprobanteFiscal.NotaCredito));
        Assert.True(TiposComprobante.LlevaVencimiento(TipoComprobanteFiscal.CreditoFiscal));
        Assert.True(TiposComprobante.LlevaVencimiento(TipoComprobanteFiscal.Gubernamental));
    }
}
