using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Documentos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Caja.Infraestructura.Persistencia.Configuraciones;

internal sealed class UnidadCajaConfiguracion : IEntityTypeConfiguration<Unidad>
{
    public void Configure(EntityTypeBuilder<Unidad> builder)
    {
        builder.ToTable("unidades");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(10);
        builder.Property(e => e.Nombre).HasMaxLength(50);
    }
}

internal sealed class CategoriaCajaConfiguracion : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> builder)
    {
        builder.ToTable("categorias");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
    }
}

internal sealed class MarcaCajaConfiguracion : IEntityTypeConfiguration<Marca>
{
    public void Configure(EntityTypeBuilder<Marca> builder)
    {
        builder.ToTable("marcas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
    }
}

internal sealed class MotivoDevolucionCajaConfiguracion : IEntityTypeConfiguration<MotivoDevolucion>
{
    public void Configure(EntityTypeBuilder<MotivoDevolucion> builder)
    {
        builder.ToTable("motivos_devolucion");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
    }
}

internal sealed class FormaPagoCajaConfiguracion : IEntityTypeConfiguration<Comun.Dominio.Ventas.FormaPago>
{
    public void Configure(EntityTypeBuilder<Comun.Dominio.Ventas.FormaPago> builder)
    {
        builder.ToTable("formas_pago");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Nombre).HasMaxLength(Comun.Dominio.Ventas.FormaPago.LargoNombre);
    }
}

internal sealed class PoliticaDocumentoCajaConfiguracion : IEntityTypeConfiguration<PoliticaDocumento>
{
    public void Configure(EntityTypeBuilder<PoliticaDocumento> builder)
    {
        builder.ToTable("politicas_documento");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Texto).HasMaxLength(PoliticaDocumento.LargoMaximo);
        builder.HasIndex(e => e.Tipo).IsUnique();
    }
}

internal sealed class ListaPrecioCajaConfiguracion : IEntityTypeConfiguration<ListaPrecio>
{
    public void Configure(EntityTypeBuilder<ListaPrecio> builder)
    {
        builder.ToTable("listas_precio");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
    }
}

internal sealed class ProductoCajaConfiguracion : IEntityTypeConfiguration<Producto>
{
    public void Configure(EntityTypeBuilder<Producto> builder)
    {
        builder.ToTable("productos");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30);
        builder.Property(e => e.CodigoBarras).HasMaxLength(50);
        builder.Property(e => e.Nombre).HasMaxLength(200);
        builder.HasIndex(e => e.Codigo);
        builder.HasIndex(e => e.CodigoBarras);
        builder.HasIndex(e => e.Nombre);
        builder.HasMany(e => e.Conversiones).WithOne().HasForeignKey(c => c.ProductoId);
        builder.HasMany(e => e.Precios).WithOne().HasForeignKey(p => p.ProductoId);
        builder.Navigation(e => e.Conversiones).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Precios).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(e => e.Componentes).WithOne().HasForeignKey(c => c.KitId);
        builder.Navigation(e => e.Componentes).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(e => e.CodigosAlternos).WithOne().HasForeignKey(c => c.ProductoId);
        builder.Navigation(e => e.CodigosAlternos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CodigoBarrasAlternoCajaConfiguracion : IEntityTypeConfiguration<CodigoBarrasAlterno>
{
    public void Configure(EntityTypeBuilder<CodigoBarrasAlterno> builder)
    {
        builder.ToTable("producto_codigos_barras");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(50);
        builder.HasIndex(e => e.Codigo);
    }
}

internal sealed class ProductoImagenCajaConfiguracion : IEntityTypeConfiguration<ProductoImagen>
{
    public void Configure(EntityTypeBuilder<ProductoImagen> builder)
    {
        builder.ToTable("producto_imagenes");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ContentType).HasMaxLength(30);
        builder.HasIndex(e => e.ProductoId);
    }
}

internal sealed class ComponenteKitCajaConfiguracion : IEntityTypeConfiguration<ComponenteKit>
{
    public void Configure(EntityTypeBuilder<ComponenteKit> builder)
    {
        builder.ToTable("producto_componentes");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => e.KitId);
    }
}

internal sealed class ConversionUnidadCajaConfiguracion : IEntityTypeConfiguration<ConversionUnidad>
{
    public void Configure(EntityTypeBuilder<ConversionUnidad> builder)
    {
        builder.ToTable("producto_conversiones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => e.CodigoBarras);
    }
}

internal sealed class PrecioProductoCajaConfiguracion : IEntityTypeConfiguration<PrecioProducto>
{
    public void Configure(EntityTypeBuilder<PrecioProducto> builder)
    {
        builder.ToTable("producto_precios");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
    }
}
