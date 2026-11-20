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
}
