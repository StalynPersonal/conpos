using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Licencias;

/// <summary>Contenido de una licencia de ConPOS. La licencia se vende por cantidad de cajas.</summary>
public sealed record DatosLicencia(
    string Id,
    string Cliente,
    string Rnc,
    int Cajas,
    DateOnly EmitidaEn,
    DateOnly? VenceEn)
{
    public bool EstaVigente(DateOnly hoy) => VenceEn is null || hoy <= VenceEn;

    /// <summary>Vigente en ese instante, contando el día en hora dominicana (no en UTC, que adelanta la fecha a las 8 p. m.).</summary>
    public bool EstaVigente(DateTimeOffset ahora) => EstaVigente(HoraDominicana.Fecha(ahora));

    /// <summary>La licencia es de la empresa con ese RNC (se comparan solo los dígitos: "101-00000-0" = "101000000").</summary>
    public bool EsDelRnc(string? rnc) => Digitos(Rnc) is { Length: > 0 } propio && propio == Digitos(rnc);

    private static string Digitos(string? texto) => new((texto ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
}
