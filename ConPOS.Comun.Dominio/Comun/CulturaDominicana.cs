using System.Globalization;

namespace ConPOS.Comun.Dominio.Comun;

/// <summary>
/// Formato de números y fechas de República Dominicana (1,038.40) para toda la aplicación, sin depender de cómo esté
/// configurado Windows en cada equipo: los campos numéricos de la interfaz toman el idioma de Windows (en un Windows en
/// español de España saldría 1.038,40) y el resto, la configuración regional.
/// </summary>
public static class CulturaDominicana
{
    public static CultureInfo Cultura { get; } = CultureInfo.ReadOnly(new CultureInfo("es-DO"));

    public static void Aplicar()
    {
        CultureInfo.DefaultThreadCurrentCulture = Cultura;
        CultureInfo.DefaultThreadCurrentUICulture = Cultura;
        CultureInfo.CurrentCulture = Cultura;
        CultureInfo.CurrentUICulture = Cultura;
    }
}
