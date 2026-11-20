namespace ConPOS.Comun.Dominio.Comun;

/// <summary>Hora de la República Dominicana: UTC−4 todo el año (sin horario de verano).</summary>
public static class HoraDominicana
{
    public static readonly TimeSpan Desfase = TimeSpan.FromHours(-4);

    /// <summary>Fecha calendario en RD de un instante (para vencimientos y "ventas de hoy").</summary>
    public static DateOnly Fecha(DateTimeOffset momento) => DateOnly.FromDateTime(momento.ToOffset(Desfase).DateTime);

    /// <summary>Inicio del día en RD, como instante.</summary>
    public static DateTimeOffset InicioDelDia(DateOnly dia) => new(dia.ToDateTime(TimeOnly.MinValue), Desfase);
}
