using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ConPOS.Caja.Infraestructura.Persistencia.Convertidores;

/// <summary>
/// SQLite no tiene tipo decimal: EF lo guardaría como TEXT y SUM/ORDER BY fallarían o perderían precisión.
/// Todos los decimal se guardan como INTEGER escalado por 10.000 (4 decimales), exacto y sumable en SQL.
/// Ver ADR 0004.
/// </summary>
public sealed class ConvertidorDecimalEntero() : ValueConverter<decimal, long>(
    valor => (long)decimal.Round(valor * Escala, MidpointRounding.AwayFromZero),
    guardado => guardado / Escala)
{
    public const decimal Escala = 10_000m;
}

public static class ConvencionesCaja
{
    public static void GuardarDecimalesComoEnteros(this ModelConfigurationBuilder configuracion)
    {
        configuracion.Properties<decimal>().HaveConversion<ConvertidorDecimalEntero>();
        configuracion.Properties<decimal?>().HaveConversion<ConvertidorDecimalEntero>();
    }
}
