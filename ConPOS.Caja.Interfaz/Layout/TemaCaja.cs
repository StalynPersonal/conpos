using MudBlazor;

namespace ConPOS.Caja.Interfaz.Layout;

/// <summary>Colores de ConPOS (los mismos de las maquetas).</summary>
public static class TemaCaja
{
    public static readonly MudTheme Tema = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1F4E9E",
            Secondary = "#C2410C",
            Success = "#15803D",
            Warning = "#B45309",
            Error = "#B91C1C",
            Background = "#EEF1F6",
        },
    };
}
