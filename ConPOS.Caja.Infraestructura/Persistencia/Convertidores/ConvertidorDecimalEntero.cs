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

/// <summary>
/// SQLite tampoco ordena ni compara DateTimeOffset (EF lo guarda como TEXT). Se guarda como INTEGER
/// con los ticks UTC: ordenable y exacto. ConPOS siempre usa UTC, así que no se pierde información.
/// </summary>
public sealed class ConvertidorFechaUtc() : ValueConverter<DateTimeOffset, long>(
    valor => valor.UtcTicks,
    guardado => new DateTimeOffset(guardado, TimeSpan.Zero));

public static class ConvencionesCaja
{
    public static void GuardarDecimalesComoEnteros(this ModelConfigurationBuilder configuracion)
    {
        configuracion.Properties<decimal>().HaveConversion<ConvertidorDecimalEntero>();
        configuracion.Properties<decimal?>().HaveConversion<ConvertidorDecimalEntero>();
    }

    public static void GuardarFechasComoTicksUtc(this ModelConfigurationBuilder configuracion)
    {
        configuracion.Properties<DateTimeOffset>().HaveConversion<ConvertidorFechaUtc>();
        configuracion.Properties<DateTimeOffset?>().HaveConversion<ConvertidorFechaUtc>();
    }
}
