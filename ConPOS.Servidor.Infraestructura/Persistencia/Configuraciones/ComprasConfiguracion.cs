using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Terminales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class SuplidorConfiguracion : IEntityTypeConfiguration<Suplidor>
{
    public void Configure(EntityTypeBuilder<Suplidor> builder)
    {
        builder.ToTable("suplidores");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Documento).HasMaxLength(11);
        builder.Property(e => e.Telefono).HasMaxLength(30);
        builder.Property(e => e.Correo).HasMaxLength(100);
        builder.Property(e => e.Direccion).HasMaxLength(200);
        builder.Property(e => e.PorcentajeIsr).HasPrecision(5, 2);
        builder.HasIndex(e => e.Documento).IsUnique();
        builder.HasIndex(e => e.Nombre);
    }
}

internal sealed class OrdenCompraConfiguracion : IEntityTypeConfiguration<OrdenCompra>
{
    public void Configure(EntityTypeBuilder<OrdenCompra> builder)
    {
        builder.ToTable("ordenes_compra");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Notas).HasMaxLength(500);
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Condicion).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => e.Estado);
        builder.HasOne<Suplidor>().WithMany().HasForeignKey(e => e.SuplidorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Almacen>().WithMany().HasForeignKey(e => e.AlmacenId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.OrdenCompraId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaOrdenCompraConfiguracion : IEntityTypeConfiguration<LineaOrdenCompra>
{
    public void Configure(EntityTypeBuilder<LineaOrdenCompra> builder)
    {
        builder.ToTable("orden_compra_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.Recibida).HasPrecision(18, 4);
        builder.Property(e => e.CostoEsperado).HasPrecision(18, 4);
        builder.HasOne<Producto>().WithMany().HasForeignKey(e => e.ProductoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RecepcionCompraConfiguracion : IEntityTypeConfiguration<RecepcionCompra>
{
    public void Configure(EntityTypeBuilder<RecepcionCompra> builder)
    {
        builder.ToTable("recepciones_compra");
        builder.ConfigurarIntegracionErp();
        builder.ConfigurarAuditable();
        builder.Property(e => e.Comprobante).HasConversion<int>();
        builder.Property(e => e.Condicion).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.NcfSuplidor).HasMaxLength(13);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.DiferenciaAutorizadaPor).HasMaxLength(50);
        builder.Property(e => e.MotivoDiferencia).HasMaxLength(300);
        builder.Property(e => e.Referencia).HasMaxLength(60);
        foreach (var monto in new[] { nameof(RecepcionCompra.Subtotal), nameof(RecepcionCompra.Itbis), nameof(RecepcionCompra.Total),
                     nameof(RecepcionCompra.ItbisRetenido), nameof(RecepcionCompra.IsrRetenido) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.Property(e => e.PorcentajeIsrRetenido).HasPrecision(5, 2);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => new { e.SuplidorId, e.NcfSuplidor });
        builder.HasOne<Suplidor>().WithMany().HasForeignKey(e => e.SuplidorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrdenCompra>().WithMany().HasForeignKey(e => e.OrdenCompraId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Almacen>().WithMany().HasForeignKey(e => e.AlmacenId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.RecepcionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaRecepcionConfiguracion : IEntityTypeConfiguration<LineaRecepcion>
{
    public void Configure(EntityTypeBuilder<LineaRecepcion> builder)
    {
        builder.ToTable("recepcion_compra_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.TasaItbis).HasConversion<int>();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.CostoUnitario).HasPrecision(18, 4);
        builder.Property(e => e.Subtotal).HasPrecision(18, 2);
        builder.Property(e => e.Itbis).HasPrecision(18, 2);
        builder.HasIndex(e => e.FechaVencimiento);
        builder.HasOne<Producto>().WithMany().HasForeignKey(e => e.ProductoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CuentaPorPagarConfiguracion : IEntityTypeConfiguration<CuentaPorPagar>
{
    public void Configure(EntityTypeBuilder<CuentaPorPagar> builder)
    {
        builder.ToTable("cuentas_pagar");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Origen).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Documento).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.Property(e => e.Saldo).HasPrecision(18, 2);
        builder.HasIndex(e => new { e.SuplidorId, e.Estado });
        builder.HasIndex(e => new { e.Origen, e.OrigenId }).IsUnique();
        builder.HasOne<Suplidor>().WithMany().HasForeignKey(e => e.SuplidorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PagoSuplidorConfiguracion : IEntityTypeConfiguration<PagoSuplidor>
{
    public void Configure(EntityTypeBuilder<PagoSuplidor> builder)
    {
        builder.ToTable("pagos_suplidor");
        builder.ConfigurarIntegracionErp();
        builder.ConfigurarAuditable();
        builder.Property(e => e.Metodo).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Referencia).HasMaxLength(60);
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => e.SuplidorId);
        builder.HasOne<Suplidor>().WithMany().HasForeignKey(e => e.SuplidorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Aplicaciones).WithOne().HasForeignKey(a => a.PagoId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Aplicaciones).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class AplicacionPagoSuplidorConfiguracion : IEntityTypeConfiguration<AplicacionPagoSuplidor>
{
    public void Configure(EntityTypeBuilder<AplicacionPagoSuplidor> builder)
    {
        builder.ToTable("pago_suplidor_aplicaciones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.HasIndex(e => e.CuentaId);
        builder.HasOne<CuentaPorPagar>().WithMany().HasForeignKey(e => e.CuentaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class NotaSuplidorConfiguracion : IEntityTypeConfiguration<NotaSuplidor>
{
    public void Configure(EntityTypeBuilder<NotaSuplidor> builder)
    {
        builder.ToTable("notas_suplidor");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Ncf).HasMaxLength(13).IsRequired();
        builder.Property(e => e.NcfModificado).HasMaxLength(13).IsRequired();
        builder.Property(e => e.Motivo).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Usuario).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Subtotal).HasPrecision(18, 2);
        builder.Property(e => e.Itbis).HasPrecision(18, 2);
        builder.Ignore(e => e.Total);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => new { e.SuplidorId, e.Ncf }).IsUnique();
        builder.HasOne<Suplidor>().WithMany().HasForeignKey(e => e.SuplidorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.NotaId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(e => e.Aplicaciones).WithOne().HasForeignKey(a => a.NotaId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Aplicaciones).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaDevolucionCompraConfiguracion : IEntityTypeConfiguration<LineaDevolucionCompra>
{
    public void Configure(EntityTypeBuilder<LineaDevolucionCompra> builder)
    {
        builder.ToTable("nota_suplidor_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.CostoUnitario).HasPrecision(18, 4);
        builder.HasOne<ConPOS.Comun.Dominio.Catalogo.Producto>().WithMany().HasForeignKey(e => e.ProductoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AplicacionNotaSuplidorConfiguracion : IEntityTypeConfiguration<AplicacionNotaSuplidor>
{
    public void Configure(EntityTypeBuilder<AplicacionNotaSuplidor> builder)
    {
        builder.ToTable("nota_suplidor_aplicaciones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.HasIndex(e => e.CuentaId);
        builder.HasOne<CuentaPorPagar>().WithMany().HasForeignKey(e => e.CuentaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CategoriaGastoConfiguracion : IEntityTypeConfiguration<CategoriaGasto>
{
    public void Configure(EntityTypeBuilder<CategoriaGasto> builder)
    {
        builder.ToTable("categorias_gasto");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Nombre).HasMaxLength(80).IsRequired();
        builder.HasIndex(e => e.Nombre).IsUnique();
    }
}

internal sealed class GastoConfiguracion : IEntityTypeConfiguration<Gasto>
{
    public void Configure(EntityTypeBuilder<Gasto> builder)
    {
        builder.ToTable("gastos");
        builder.ConfigurarIntegracionErp();
        builder.ConfigurarAuditable();
        builder.Property(e => e.Descripcion).HasMaxLength(300).IsRequired();
        builder.Property(e => e.ProveedorNombre).HasMaxLength(150);
        builder.Property(e => e.ProveedorDocumento).HasMaxLength(11);
        builder.Property(e => e.Comprobante).HasConversion<int>();
        builder.Property(e => e.Metodo).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Ncf).HasMaxLength(13);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Subtotal).HasPrecision(18, 2);
        builder.Property(e => e.Itbis).HasPrecision(18, 2);
        builder.Property(e => e.Total).HasPrecision(18, 2);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => e.Fecha);
        builder.HasIndex(e => e.PorClasificar);
        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => e.MovimientoCajaId).IsUnique();
        builder.HasOne<CategoriaGasto>().WithMany().HasForeignKey(e => e.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Suplidor>().WithMany().HasForeignKey(e => e.SuplidorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);
    }
}
