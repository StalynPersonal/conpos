using ConPOS.Servidor.Interfaz.Componentes;

namespace ConPOS.Pruebas.Servidor;

/// <summary>El panel muestra las horas en hora dominicana, sin importar la zona horaria del equipo del servidor.</summary>
public sealed class FechasPanelTests
{
    [Fact]
    public void Una_hora_utc_se_muestra_en_hora_dominicana()
    {
        var enRd = new DateTimeOffset(2027, 1, 1, 2, 30, 0, TimeSpan.Zero).EnRd();

        Assert.Equal(new DateTime(2026, 12, 31, 22, 30, 0), enRd.DateTime);   // 2:30 a. m. UTC = 10:30 p. m. del día anterior en RD
        Assert.Equal(TimeSpan.FromHours(-4), enRd.Offset);
    }
}
