namespace ConPOS.Comun.Dominio.Clientes;

/// <summary>
/// Totales de puntos de fidelidad de un cliente. El vencimiento no se guarda: se calcula. Los canjes y devoluciones
/// gastan primero los puntos más viejos, así que vence lo ganado antes del corte que no se haya gastado. En la práctica
/// el saldo es lo neto, pero nunca más de lo ganado en los últimos meses del programa.
/// </summary>
/// <param name="Ganados">En ventas y abonos.</param>
/// <param name="Canjeados">Usados como forma de pago.</param>
/// <param name="Descontados">Quitados por devoluciones.</param>
/// <param name="GanadosAntesDelCorte">Ganados antes del corte de vencimiento (0 si no vencen).</param>
/// <param name="GanadosAntesDelAviso">Ganados antes del corte de aviso (vencen en los próximos días).</param>
public sealed record TotalesPuntos(int Ganados, int Canjeados, int Descontados, int GanadosAntesDelCorte = 0, int GanadosAntesDelAviso = 0)
{
    public static TotalesPuntos Cero { get; } = new(0, 0, 0);

    public int Consumidos => Canjeados + Descontados;

    public int Vencidos => Math.Max(0, GanadosAntesDelCorte - Consumidos);

    /// <summary>Los que vencerán en los próximos días de aviso (sin contar los ya vencidos).</summary>
    public int PorVencer => Math.Max(0, Math.Max(0, GanadosAntesDelAviso - Consumidos) - Vencidos);

    public int Saldo => Ganados - Consumidos - Vencidos;
}
