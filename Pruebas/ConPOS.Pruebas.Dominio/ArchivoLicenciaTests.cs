using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Licencias;

namespace ConPOS.Pruebas.Dominio;

public sealed class ArchivoLicenciaTests
{
    private static readonly (string Privada, string Publica) Claves = ArchivoLicencia.GenerarClaves();

    private static DatosLicencia Datos(int cajas = 3, DateOnly? vence = null) =>
        new("lic-1", "Ferretería X", "101000000", cajas, new DateOnly(2026, 11, 19), vence);

    [Fact]
    public void Una_licencia_firmada_se_verifica_con_la_clave_publica()
    {
        var archivo = ArchivoLicencia.Firmar(Datos(), Claves.Privada);

        var datos = ArchivoLicencia.Verificar(archivo, Claves.Publica);

        Assert.Equal(Datos(), datos);
    }

    [Fact]
    public void Cambiar_la_cantidad_de_cajas_invalida_la_firma()
    {
        var archivo = ArchivoLicencia.Firmar(Datos(cajas: 3), Claves.Privada);
        var envoltorio = System.Text.Json.JsonDocument.Parse(archivo).RootElement;
        var datosJson = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(envoltorio.GetProperty("datos").GetString()!));
        var alterados = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(datosJson.Replace("\"cajas\": 3", "\"cajas\": 50")));
        var falsificado = archivo.Replace(envoltorio.GetProperty("datos").GetString()!, alterados);

        var error = Assert.Throws<DominioException>(() => ArchivoLicencia.Verificar(falsificado, Claves.Publica));
        Assert.Contains("firma", error.Message);
    }

    [Fact]
    public void Una_licencia_de_otro_proveedor_no_es_valida()
    {
        var otras = ArchivoLicencia.GenerarClaves();
        var archivo = ArchivoLicencia.Firmar(Datos(), otras.ClavePrivadaPem);

        Assert.Throws<DominioException>(() => ArchivoLicencia.Verificar(archivo, Claves.Publica));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no es json")]
    [InlineData("{\"formato\":\"otro\",\"datos\":\"\",\"firma\":\"\"}")]
    public void Un_archivo_danado_da_un_error_claro(string contenido)
    {
        Assert.Throws<DominioException>(() => ArchivoLicencia.Verificar(contenido, Claves.Publica));
    }

    [Fact]
    public void La_vigencia_respeta_la_fecha_de_vencimiento()
    {
        var licencia = Datos(vence: new DateOnly(2027, 1, 31));

        Assert.True(licencia.EstaVigente(new DateOnly(2027, 1, 31)));
        Assert.False(licencia.EstaVigente(new DateOnly(2027, 2, 1)));
        Assert.True(Datos(vence: null).EstaVigente(new DateOnly(2099, 1, 1)));
    }

    [Fact]
    public void La_licencia_vence_al_terminar_el_dia_en_hora_dominicana_no_en_utc()
    {
        var licencia = Datos(vence: new DateOnly(2027, 1, 31));
        var rd = TimeSpan.FromHours(-4);

        // 31/01 a las 10 p. m. en RD ya es 01/02 en UTC: todavía debe estar vigente.
        Assert.True(licencia.EstaVigente(new DateTimeOffset(2027, 1, 31, 22, 0, 0, rd)));
        Assert.False(licencia.EstaVigente(new DateTimeOffset(2027, 2, 1, 0, 0, 0, rd)));
    }
}
