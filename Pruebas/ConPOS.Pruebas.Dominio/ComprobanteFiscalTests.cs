using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Pruebas.Dominio;

public sealed class ComprobanteFiscalTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static ComprobanteFiscal Comprobante(bool esResumen = false) => new(
        Guid.CreateVersion7(), Guid.CreateVersion7(), "E310000000001", TipoComprobanteFiscal.CreditoFiscal, esResumen, "<ECF/>",
        esResumen ? "<RFCE/>" : null, "abc123", Ahora, 118m, "131922058", Ahora);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(6, 32)]
    [InlineData(7, 60)]
    [InlineData(20, 60)]
    public void La_espera_entre_reintentos_crece_hasta_una_hora(int intentos, int minutos) =>
        Assert.Equal(TimeSpan.FromMinutes(minutos), EsperaFiscal.Calcular(intentos));

    [Fact]
    public void Recepcion_consulta_y_resultado_definitivo()
    {
        var c = Comprobante();
        Assert.Equal(EstadoFiscal.PendienteEnvio, c.Estado);

        c.RegistrarRecepcion("TRK-1", Ahora);
        Assert.Equal((EstadoFiscal.EnProceso, "TRK-1"), (c.Estado, c.TrackId));

        c.RegistrarResultado(EstadoFiscal.EnProceso, null, Ahora);    // todavía validando
        Assert.Equal(Ahora.AddMinutes(1), c.ProximoIntento);

        c.RegistrarResultado(EstadoFiscal.AceptadoCondicional, "Aceptado con observaciones", Ahora.AddMinutes(2));
        Assert.True(c.EsFinal);
        Assert.Equal(Ahora.AddMinutes(2), c.ResueltoEn);
        Assert.Throws<DominioException>(() => c.ReintentarAhora(Ahora));

        // Un error de red posterior no cambia una respuesta definitiva.
        c.RegistrarErrorComunicacion("sin red", Ahora);
        Assert.Equal(EstadoFiscal.AceptadoCondicional, c.Estado);
    }

    [Fact]
    public void Sin_comunicacion_se_programa_el_reintento_y_en_proceso_sigue_en_proceso()
    {
        var c = Comprobante();
        c.RegistrarErrorComunicacion("sin red", Ahora);
        c.RegistrarErrorComunicacion("sin red", Ahora);
        Assert.Equal((EstadoFiscal.ErrorComunicacion, 2), (c.Estado, c.Intentos));
        Assert.Equal(Ahora.AddMinutes(2), c.ProximoIntento);

        c.ReintentarAhora(Ahora);
        Assert.Equal(Ahora, c.ProximoIntento);

        var enProceso = Comprobante();
        enProceso.RegistrarRecepcion("TRK-2", Ahora);
        enProceso.RegistrarErrorComunicacion("sin red", Ahora);
        Assert.Equal(EstadoFiscal.EnProceso, enProceso.Estado);   // ya tiene TrackId: solo se vuelve a consultar
    }

    [Fact]
    public void Un_resumen_sin_rfce_no_se_acepta() =>
        Assert.Throws<DominioException>(() => new ComprobanteFiscal(Guid.CreateVersion7(), Guid.CreateVersion7(), "E320000000001",
            TipoComprobanteFiscal.Consumo, true, "<ECF/>", null, "abc123", Ahora, 100m, null, Ahora));

    [Fact]
    public void Retirar_lo_no_asignado_saca_los_numeros_del_pool()
    {
        var rango = new RangoSecuencia(TipoComprobanteFiscal.Consumo, 1, 1000, new DateOnly(2027, 12, 31), new DateOnly(2026, 11, 20));
        rango.Tomar(300, new DateOnly(2026, 11, 20));

        Assert.Equal((301L, 1000L), rango.RetirarDisponibles());
        Assert.Equal(0, rango.Disponibles);
        Assert.Throws<DominioException>(() => rango.RetirarDisponibles());
        Assert.Throws<DominioException>(() => rango.Tomar(1, new DateOnly(2026, 11, 20)));
    }

    [Fact]
    public void Activar_el_envio_exige_certificado()
    {
        var configuracion = new ConfiguracionFiscal(AmbienteDgii.Pruebas);
        Assert.Throws<DominioException>(() => configuracion.Actualizar(AmbienteDgii.Produccion, null, true));

        configuracion.Actualizar(AmbienteDgii.Produccion, "ab cd ef", true);
        Assert.Equal("ABCDEF", configuracion.HuellaCertificado);
    }
}
