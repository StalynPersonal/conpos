using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Servidor.Interfaz.Componentes;

/// <summary>
/// Fechas y horas del panel siempre en hora dominicana (UTC−4), sin depender de la zona horaria configurada en el
/// equipo donde corre el servidor (un Windows en otra zona u hora UTC mostraba las horas corridas y "hoy" equivocado).
/// </summary>
public static class FechasPanel
{
    /// <summary>El instante expresado en hora dominicana (en lugar de <c>ToLocalTime()</c>).</summary>
    public static DateTimeOffset EnRd(this DateTimeOffset momento) => momento.ToOffset(HoraDominicana.Desfase);

    /// <summary>Fecha de hoy en RD, como <see cref="DateTime"/> para los selectores de fecha (en lugar de <c>DateTime.Today</c>).</summary>
    public static DateTime Hoy => HoraDominicana.Fecha(DateTimeOffset.UtcNow).ToDateTime(TimeOnly.MinValue);
}
