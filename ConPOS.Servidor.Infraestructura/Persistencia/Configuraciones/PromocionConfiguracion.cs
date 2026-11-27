using System.Text.Json;
using ConPOS.Comun.Dominio.Promociones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class PromocionConfiguracion : IEntityTypeConfiguration<Promocion>
{
    public void Configure(EntityTypeBuilder<Promocion> builder)
    {
        builder.ToTable("promociones");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(60).IsRequired();
        builder.Property(e => e.Tipo).HasConversion<int>();
        foreach (var monto in new[] { nameof(Promocion.TopePorVenta), nameof(Promocion.PrecioPaquete), nameof(Promocion.MontoMinimo), nameof(Promocion.DescuentoMonto) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.Property(e => e.Porcentaje).HasPrecision(7, 4);
        builder.Property(e => e.ListasPrecio).ComoJson("jsonb");
        builder.Property(e => e.Sucursales).ComoJson("jsonb");
        builder.Property(e => e.Reglas).ComoJson("jsonb");
        builder.HasIndex(e => e.Activa);
    }
}

/// <summary>Listas pequeñas de la promoción guardadas como JSON en una columna (no se consultan por dentro).</summary>
internal static class JsonColumna
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static PropertyBuilder<IReadOnlyList<T>> ComoJson<T>(this PropertyBuilder<IReadOnlyList<T>> propiedad, string? tipoColumna = null)
    {
        propiedad.HasConversion(
                lista => JsonSerializer.Serialize(lista, Opciones),
                texto => JsonSerializer.Deserialize<List<T>>(texto, Opciones) ?? new List<T>(),
                new ValueComparer<IReadOnlyList<T>>(
                    (a, b) => a!.SequenceEqual(b!),
                    lista => lista.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
                    lista => lista.ToList()))
            .IsRequired();
        if (tipoColumna is not null)
        {
            propiedad.HasColumnType(tipoColumna);
        }

        return propiedad;
    }
}
