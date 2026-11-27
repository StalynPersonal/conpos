using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Caja.Infraestructura.Persistencia.Configuraciones;

internal sealed class ExistenciaConocidaConfiguracion : IEntityTypeConfiguration<ExistenciaConocida>
{
    public void Configure(EntityTypeBuilder<ExistenciaConocida> builder)
    {
        builder.ToTable("existencias_conocidas");
        builder.HasKey(e => new { e.ProductoId, e.AlmacenId });
    }
}

internal sealed class MovimientoInventarioLocalConfiguracion : IEntityTypeConfiguration<MovimientoInventarioLocal>
{
    public void Configure(EntityTypeBuilder<MovimientoInventarioLocal> builder)
    {
        builder.ToTable("movimientos_inventario");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Tipo).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Referencia).HasMaxLength(100);
        builder.HasIndex(e => new { e.ProductoId, e.AlmacenId, e.Sincronizado });
        builder.HasIndex(e => e.OrigenLineaId);
    }
}
