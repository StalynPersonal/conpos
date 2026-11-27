using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Inventario;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class ExistenciaConfiguracion : IEntityTypeConfiguration<Existencia>
{
    public void Configure(EntityTypeBuilder<Existencia> builder)
    {
        builder.ToTable("existencias");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.CostoPromedio).HasPrecision(18, 4);
        builder.Ignore(e => e.Valor);
        // Una fila por producto y almacén: lo exige el INSERT ... ON CONFLICT del repositorio.
        builder.HasIndex(e => new { e.ProductoId, e.AlmacenId }).IsUnique();
        builder.HasOne<Producto>().WithMany().HasForeignKey(e => e.ProductoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Almacen>().WithMany().HasForeignKey(e => e.AlmacenId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MovimientoInventarioConfiguracion : IEntityTypeConfiguration<MovimientoInventario>
{
    public void Configure(EntityTypeBuilder<MovimientoInventario> builder)
    {
        builder.ToTable("movimientos_inventario");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Tipo).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.CostoUnitario).HasPrecision(18, 4);
        builder.Property(e => e.SaldoDespues).HasPrecision(18, 4);
        builder.Property(e => e.CostoPromedioDespues).HasPrecision(18, 4);
        builder.Property(e => e.Referencia).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Motivo).HasMaxLength(300);
        builder.Property(e => e.Usuario).HasMaxLength(100);
        builder.Ignore(e => e.EsEntrada);
        builder.Ignore(e => e.CantidadConSigno);
        builder.HasIndex(e => e.OrigenLineaId);

        // Orden de aplicación: el kárdex se lee en el orden en que el servidor aplicó los movimientos.
        builder.Property<long>("Orden").UseIdentityAlwaysColumn();
        builder.HasIndex("ProductoId", "AlmacenId", "Orden");
        builder.HasIndex(e => e.Fecha);

        builder.HasOne<Producto>().WithMany().HasForeignKey(e => e.ProductoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Almacen>().WithMany().HasForeignKey(e => e.AlmacenId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConteoInventarioConfiguracion : IEntityTypeConfiguration<ConteoInventario>
{
    public void Configure(EntityTypeBuilder<ConteoInventario> builder)
    {
        builder.ToTable("conteos_inventario");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Motivo).HasMaxLength(300);
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasOne<Almacen>().WithMany().HasForeignKey(e => e.AlmacenId).OnDelete(DeleteBehavior.Restrict);

        builder.OwnsMany(e => e.Lineas, linea =>
        {
            linea.ToTable("conteo_lineas");
            linea.WithOwner().HasForeignKey("ConteoId");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).ValueGeneratedNever();
            linea.Property(l => l.CantidadSistema).HasPrecision(18, 4);
            linea.Property(l => l.CantidadContada).HasPrecision(18, 4);
            linea.Property(l => l.DiferenciaAplicada).HasPrecision(18, 4);
        });
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TransferenciaConfiguracion : IEntityTypeConfiguration<Transferencia>
{
    public void Configure(EntityTypeBuilder<Transferencia> builder)
    {
        builder.ToTable("transferencias");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(e => e.Referencia);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasOne<Almacen>().WithMany().HasForeignKey(e => e.AlmacenOrigenId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Almacen>().WithMany().HasForeignKey(e => e.AlmacenDestinoId).OnDelete(DeleteBehavior.Restrict);

        builder.OwnsMany(e => e.Lineas, linea =>
        {
            linea.ToTable("transferencia_lineas");
            linea.WithOwner().HasForeignKey("TransferenciaId");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).ValueGeneratedNever();
            linea.Property(l => l.CantidadEnviada).HasPrecision(18, 4);
            linea.Property(l => l.CantidadRecibida).HasPrecision(18, 4);
            linea.Property(l => l.CostoUnitario).HasPrecision(18, 4);
            linea.Ignore(l => l.Diferencia);
        });
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
