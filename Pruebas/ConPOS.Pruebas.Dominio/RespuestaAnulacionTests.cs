using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Fiscal.Dgii;

namespace ConPOS.Pruebas.Dominio;

/// <summary>La respuesta del ANECF se clasifica por los mensajes que publica la DGII (no hay tabla de códigos).</summary>
public sealed class RespuestaAnulacionTests
{
    [Theory]
    [InlineData("Las secuencias fueron anuladas correctamente.", EstadoAnulacion.Aceptada)]
    [InlineData("Las secuencias fueron anuladas correctamente. Con excepción de las secuencias del detalle", EstadoAnulacion.Parcial)]
    [InlineData("Las secuencias que está intentando anular han sido utilizadas", EstadoAnulacion.Rechazada)]
    [InlineData("No fue posible anular las siguientes secuencias", EstadoAnulacion.Rechazada)]
    [InlineData("La firma del documento no es válida", EstadoAnulacion.Rechazada)]
    [InlineData("El valor del campoSecuenciaeNCFDesde es mayor al del campo SecuenciaeNCFHasta", EstadoAnulacion.Rechazada)]
    [InlineData("El RNC del certificado no está delegado para realizar transacciones para el RNC", EstadoAnulacion.Rechazada)]
    [InlineData("Algo que la DGII no documentó", EstadoAnulacion.Parcial)]
    public void Clasifica_por_el_mensaje(string mensaje, EstadoAnulacion esperado) =>
        Assert.Equal(esperado, RespuestaAnulacion.Clasificar(null, [null, mensaje]));

    [Fact]
    public void Sin_mensajes_vale_el_codigo_y_si_no_hay_nada_se_acepta()
    {
        Assert.Equal(EstadoAnulacion.Rechazada, RespuestaAnulacion.Clasificar("2", []));
        Assert.Equal(EstadoAnulacion.Aceptada, RespuestaAnulacion.Clasificar("1", []));
        Assert.Equal(EstadoAnulacion.Aceptada, RespuestaAnulacion.Clasificar(null, [null, " "]));
    }

    [Fact]
    public void La_anulacion_guarda_el_resultado_parcial()
    {
        var anulacion = new AnulacionSecuencia(TipoComprobanteFiscal.Consumo, 1, 10, "Caja dada de baja", null, null, DateTimeOffset.UtcNow);
        anulacion.RegistrarResultado(EstadoAnulacion.Parcial, "Con excepción de las secuencias del detalle", DateTimeOffset.UtcNow);
        Assert.Equal(EstadoAnulacion.Parcial, anulacion.Estado);
        Assert.Equal("Parcial: revisar mensajes", EstadosAnulacion.Nombre(anulacion.Estado));
        Assert.Throws<DominioException>(() => anulacion.RegistrarResultado(EstadoAnulacion.Pendiente, null, DateTimeOffset.UtcNow));
    }
}
