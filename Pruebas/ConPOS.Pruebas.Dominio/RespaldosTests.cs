using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Respaldos;

namespace ConPOS.Pruebas.Dominio;

/// <summary>Fase 14: cuándo le toca el respaldo diario del servidor y qué carpetas se aceptan.</summary>
public sealed class RespaldosTests
{
    /// <summary>Hora dominicana (−04:00) del 20/11/2026.</summary>
    private static DateTimeOffset A(int hora, int minuto = 0) => new(2026, 11, 20, hora, minuto, 0, TimeSpan.FromHours(-4));

    [Fact]
    public void El_respaldo_toca_una_vez_al_dia_despues_de_la_hora_y_reintenta_a_la_hora_si_falla()
    {
        var c = new ConfiguracionRespaldo(); // 23:00 por defecto
        c.Actualizar(true, new TimeOnly(22, 0), null, null, 30);

        Assert.False(c.Corresponde(A(21, 59)));
        Assert.True(c.Corresponde(A(22, 0)));

        c.RegistrarFallo(A(22, 0), "disco lleno");
        Assert.False(c.Corresponde(A(22, 30)));   // espera una hora antes de reintentar
        Assert.True(c.Corresponde(A(23, 0)));

        c.RegistrarExito(A(23, 0), "conpos-20261120-230000.dump");
        Assert.Null(c.UltimoError);
        Assert.False(c.Corresponde(A(23, 59)));   // ya se hizo el de hoy
        Assert.True(c.Corresponde(A(22, 0).AddDays(1)));

        c.Actualizar(false, new TimeOnly(22, 0), null, null, 30);
        Assert.False(c.Corresponde(A(22, 0).AddDays(2)));
    }

    [Fact]
    public void Las_carpetas_deben_ser_rutas_completas_y_distintas()
    {
        var c = new ConfiguracionRespaldo();

        Assert.Throws<DominioException>(() => c.Actualizar(true, new TimeOnly(23, 0), "respaldos", null, 30));
        Assert.Throws<DominioException>(() => c.Actualizar(true, new TimeOnly(23, 0), @"D:\Respaldos", @"D:\Respaldos\", 30));
        Assert.Throws<DominioException>(() => c.Actualizar(true, new TimeOnly(23, 0), null, null, 0));

        c.Actualizar(true, new TimeOnly(23, 0), @"D:\Respaldos", @"\\nas\conpos", 15);
        Assert.Equal((@"D:\Respaldos", @"\\nas\conpos", 15), (c.CarpetaPrincipal, c.CarpetaSecundaria, c.DiasRetencion));
        c.Actualizar(true, new TimeOnly(23, 0), "  ", null, 15);
        Assert.Null(c.CarpetaPrincipal); // vacía = carpeta predeterminada
    }
}
