using ConPOS.Comun.Dominio.Catalogo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class UnidadConfiguracion : IEntityTypeConfiguration<Unidad>
{
    public void Configure(EntityTypeBuilder<Unidad> builder)
    {
        builder.ToTable("unidades");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Codigo).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Nombre).HasMaxLength(50).IsRequired();
        builder.HasIndex(e => e.Codigo).IsUnique().HasFilter("eliminado = false");
    }
}

internal sealed class CategoriaConfiguracion : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> builder)
    {
        builder.ToTable("categorias");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(100).IsRequired();
    }
}

internal sealed class MarcaConfiguracion : IEntityTypeConfiguration<Marca>
{
    public void Configure(EntityTypeBuilder<Marca> builder)
    {
        builder.ToTable("marcas");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(100).IsRequired();
    }
}

internal sealed class FormaPagoConfiguracion : IEntityTypeConfiguration<Comun.Dominio.Ventas.FormaPago>
{
    public void Configure(EntityTypeBuilder<Comun.Dominio.Ventas.FormaPago> builder)
    {
        builder.ToTable("formas_pago");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(Comun.Dominio.Ventas.FormaPago.LargoNombre).IsRequired();
        builder.Property(e => e.Tipo).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class MotivoDevolucionConfiguracion : IEntityTypeConfiguration<MotivoDevolucion>
{
    public void Configure(EntityTypeBuilder<MotivoDevolucion> builder)
    {
        builder.ToTable("motivos_devolucion");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(100).IsRequired();
    }
}

internal sealed class ListaPrecioConfiguracion : IEntityTypeConfiguration<ListaPrecio>
{
    public void Configure(EntityTypeBuilder<ListaPrecio> builder)
    {
        builder.ToTable("listas_precio");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(80).IsRequired();
    }
}

internal sealed class ProductoConfiguracion : IEntityTypeConfiguration<Producto>
{
    public void Configure(EntityTypeBuilder<Producto> builder)
    {
        builder.ToTable("productos");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Codigo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.CodigoBarras).HasMaxLength(50);
        builder.Property(e => e.Nombre).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(500);
        builder.Property(e => e.StockMinimo).HasPrecision(18, 4);
        builder.HasIndex(e => e.Codigo).IsUnique().HasFilter("eliminado = false");
        builder.HasIndex(e => e.CodigoBarras).IsUnique().HasFilter("codigo_barras IS NOT NULL AND eliminado = false");
        builder.HasIndex(e => e.Nombre);
        // Búsqueda "contiene" del panel (ILIKE '%texto%'). El segundo argumento de HasIndex es el nombre en el MODELO; sin
        // HasDatabaseName la convención snake_case lo llamaba igual que el índice normal (ix_productos_nombre) y EF no lo creaba.
        builder.HasIndex(e => e.Nombre, "ix_productos_nombre_trgm").HasDatabaseName("ix_productos_nombre_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(e => e.Codigo, "ix_productos_codigo_trgm").HasDatabaseName("ix_productos_codigo_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");

        builder.HasOne<Categoria>().WithMany().HasForeignKey(e => e.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Marca>().WithMany().HasForeignKey(e => e.MarcaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unidad>().WithMany().HasForeignKey(e => e.UnidadBaseId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(e => e.Conversiones).WithOne().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Precios).WithOne().HasForeignKey(p => p.ProductoId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(e => e.Conversiones).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Precios).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(e => e.Componentes).WithOne().HasForeignKey(c => c.KitId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(e => e.Componentes).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(e => e.CodigosAlternos).WithOne().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(e => e.CodigosAlternos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CodigoBarrasAlternoConfiguracion : IEntityTypeConfiguration<CodigoBarrasAlterno>
{
    public void Configure(EntityTypeBuilder<CodigoBarrasAlterno> builder)
    {
        builder.ToTable("producto_codigos_barras");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Codigo).HasMaxLength(50).IsRequired();
        builder.HasIndex(e => e.Codigo).IsUnique().HasFilter("eliminado = false");
        builder.HasIndex(e => e.ProductoId);
    }
}

internal sealed class ProductoImagenConfiguracion : IEntityTypeConfiguration<ProductoImagen>
{
    public void Configure(EntityTypeBuilder<ProductoImagen> builder)
    {
        builder.ToTable("producto_imagenes");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Datos).IsRequired();
        builder.Property(e => e.ContentType).HasMaxLength(30).IsRequired();
        // Una imagen por producto (vigente): el índice filtra las quitadas para permitir reponerla.
        builder.HasIndex(e => e.ProductoId).IsUnique().HasFilter("eliminado = false");
    }
}

internal sealed class ComponenteKitConfiguracion : IEntityTypeConfiguration<ComponenteKit>
{
    public void Configure(EntityTypeBuilder<ComponenteKit> builder)
    {
        builder.ToTable("producto_componentes");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.HasIndex(e => new { e.KitId, e.ComponenteId }).IsUnique().HasFilter("eliminado = false");
        builder.HasIndex(e => e.ComponenteId);
        builder.HasOne<Producto>().WithMany().HasForeignKey(e => e.ComponenteId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConversionUnidadConfiguracion : IEntityTypeConfiguration<ConversionUnidad>
{
    public void Configure(EntityTypeBuilder<ConversionUnidad> builder)
    {
        builder.ToTable("producto_conversiones");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Factor).HasPrecision(18, 4);
        builder.Property(e => e.CodigoBarras).HasMaxLength(50);
        builder.HasIndex(e => new { e.ProductoId, e.UnidadId }).IsUnique().HasFilter("eliminado = false");
        builder.HasIndex(e => e.CodigoBarras);
        builder.HasOne<Unidad>().WithMany().HasForeignKey(e => e.UnidadId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PrecioProductoConfiguracion : IEntityTypeConfiguration<PrecioProducto>
{
    public void Configure(EntityTypeBuilder<PrecioProducto> builder)
    {
        builder.ToTable("producto_precios");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.CantidadMinima).HasPrecision(18, 4);
        builder.Property(e => e.Precio).HasPrecision(18, 4);
        builder.Property(e => e.Etiqueta).HasMaxLength(40);
        builder.HasIndex(e => new { e.ProductoId, e.ListaPrecioId, e.CantidadMinima }).IsUnique().HasFilter("eliminado = false");
        builder.HasOne<ListaPrecio>().WithMany().HasForeignKey(e => e.ListaPrecioId).OnDelete(DeleteBehavior.Restrict);
    }
}
