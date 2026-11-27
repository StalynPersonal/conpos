using System.Text.Json;
using ConPOS.Comun.Dominio.Promociones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Caja.Infraestructura.Persistencia.Configuraciones;

/// <summary>Réplica local de las promociones (fase 15). Las listas y reglas van como JSON en texto.</summary>
internal sealed class PromocionCajaConfiguracion : IEntityTypeConfiguration<Promocion>
{
    public void Configure(EntityTypeBuilder<Promocion> builder)
    {
        builder.ToTable("promociones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Nombre).HasMaxLength(60);
        builder.Property(e => e.Tipo).HasConversion<int>();
        builder.Property(e => e.ListasPrecio).ComoJson();
        builder.Property(e => e.Sucursales).ComoJson();
        builder.Property(e => e.Reglas).ComoJson();
        builder.HasIndex(e => e.Activa);
    }
}

internal static class JsonColumnaCaja
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static PropertyBuilder<IReadOnlyList<T>> ComoJson<T>(this PropertyBuilder<IReadOnlyList<T>> propiedad) =>
        propiedad.HasConversion(
                lista => JsonSerializer.Serialize(lista, Opciones),
                texto => JsonSerializer.Deserialize<List<T>>(texto, Opciones) ?? new List<T>(),
                new ValueComparer<IReadOnlyList<T>>(
                    (a, b) => a!.SequenceEqual(b!),
                    lista => lista.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
                    lista => lista.ToList()))
            .IsRequired();
}
