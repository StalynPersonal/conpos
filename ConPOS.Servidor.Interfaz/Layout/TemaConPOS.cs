using MudBlazor;

namespace ConPOS.Servidor.Interfaz.Layout;

/// <summary>Colores de ConPOS (los mismos de las maquetas).</summary>
public static class TemaConPOS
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
            AppbarBackground = "#FFFFFF",
            AppbarText = "#1F2937",
            DrawerBackground = "#1F2937",
            DrawerText = "#E5E7EB",
            DrawerIcon = "#E5E7EB",
            Background = "#F4F6FA",
        },
    };
}
