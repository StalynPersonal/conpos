using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Fiscal.Comprobantes;

namespace ConPOS.Pruebas.Dominio;

public sealed class FormatoENcfTests
{
    [Theory]
    [InlineData(TipoComprobanteFiscal.CreditoFiscal, 1, "E310000000001")]
    [InlineData(TipoComprobanteFiscal.Consumo, 4589, "E320000004589")]
    [InlineData(TipoComprobanteFiscal.NotaCredito, 9_999_999_999, "E349999999999")]
    public void Formatea_tipo_y_secuencia(TipoComprobanteFiscal tipo, long secuencia, string esperado)
    {
        Assert.Equal(esperado, FormatoENcf.Formatear(tipo, secuencia));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10_000_000_000)]
    public void Rechaza_secuencias_fuera_de_rango(long secuencia)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FormatoENcf.Formatear(TipoComprobanteFiscal.Consumo, secuencia));
    }

    [Theory]
    [InlineData("E310000000001", true)]
    [InlineData("E450000000004", true)]
    [InlineData("E350000000001", false)] // tipo 35 no existe
    [InlineData("E310000000000", false)] // secuencia 0
    [InlineData("B0100000001", false)]   // NCF tradicional
    [InlineData("E31000000001", false)]  // 12 caracteres
    [InlineData("E31000000000A", false)]
    [InlineData(null, false)]
    public void Valida_el_formato(string? valor, bool esperado)
    {
        Assert.Equal(esperado, FormatoENcf.EsValido(valor));
    }
}
