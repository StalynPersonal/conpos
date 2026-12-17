using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Caja.Infraestructura.Persistencia.Configuraciones;

internal sealed class ClienteCajaConfiguracion : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> builder)
    {
        builder.ToTable("clientes");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Nombre).HasMaxLength(150);
        builder.Property(e => e.Documento).HasMaxLength(11);
        builder.Ignore(e => e.CreditoDisponible);
        builder.HasIndex(e => e.Nombre);
        builder.HasIndex(e => e.Documento);
    }
}

internal sealed class SuplidorCajaConfiguracion : IEntityTypeConfiguration<ConPOS.Comun.Dominio.Compras.Suplidor>
{
    public void Configure(EntityTypeBuilder<ConPOS.Comun.Dominio.Compras.Suplidor> builder)
    {
        builder.ToTable("suplidores");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Nombre).HasMaxLength(150);
        builder.Property(e => e.Documento).HasMaxLength(11);
        builder.HasIndex(e => e.Nombre);

        // La retención de ISR solo se usa en el servidor (recepciones con E41).
        builder.Ignore(e => e.TipoRetencionIsr);
        builder.Ignore(e => e.PorcentajeIsr);

        // El tipo (mercancía/gastos) solo filtra listas del panel; a la caja le llegan todos para "Pago a suplidor".
        builder.Ignore(e => e.Tipo);
    }
}

internal sealed class CuentaPorCobrarCajaConfiguracion : IEntityTypeConfiguration<CuentaPorCobrar>
{
    public void Configure(EntityTypeBuilder<CuentaPorCobrar> builder)
    {
        builder.ToTable("cuentas_cobrar");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.NumeroVenta).HasMaxLength(20);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.HasIndex(e => new { e.ClienteId, e.Estado });
    }
}

internal sealed class AbonoCajaConfiguracion : IEntityTypeConfiguration<Abono>
{
    public void Configure(EntityTypeBuilder<Abono> builder)
    {
        builder.ToTable("abonos");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ClienteNombre).HasMaxLength(150);
        builder.Property(e => e.Referencia).HasMaxLength(60);
        builder.Property(e => e.FormaPagoNombre).HasMaxLength(60);
        builder.Property(e => e.Usuario).HasMaxLength(50);
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => e.TurnoId);
        builder.HasIndex(e => e.ClienteId);
        builder.HasMany(e => e.Aplicaciones).WithOne().HasForeignKey(a => a.AbonoId);
        builder.Navigation(e => e.Aplicaciones).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class AplicacionAbonoCajaConfiguracion : IEntityTypeConfiguration<AplicacionAbono>
{
    public void Configure(EntityTypeBuilder<AplicacionAbono> builder)
    {
        builder.ToTable("abono_aplicaciones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => e.CuentaId);
    }
}

internal sealed class CotizacionCajaConfiguracion : IEntityTypeConfiguration<Cotizacion>
{
    public void Configure(EntityTypeBuilder<Cotizacion> builder)
    {
        builder.ToTable("cotizaciones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(50);
        builder.Property(e => e.ClienteNombre).HasMaxLength(150);
        builder.Property(e => e.ClienteDocumento).HasMaxLength(11);
        builder.Property(e => e.AnuladaPor).HasMaxLength(50);
        builder.Property(e => e.MotivoAnulacion).HasMaxLength(200);
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.Ignore(e => e.DesgloseItbis);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.CotizacionId);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaCotizacionCajaConfiguracion : IEntityTypeConfiguration<LineaCotizacion>
{
    public void Configure(EntityTypeBuilder<LineaCotizacion> builder)
    {
        builder.ToTable("cotizacion_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30);
        builder.Property(e => e.Descripcion).HasMaxLength(200);
        builder.Property(e => e.Unidad).HasMaxLength(10);
        builder.Property(e => e.Etiqueta).HasMaxLength(50);
    }
}

internal sealed class DevolucionCajaConfiguracion : IEntityTypeConfiguration<Devolucion>
{
    public void Configure(EntityTypeBuilder<Devolucion> builder)
    {
        builder.ToTable("devoluciones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(50);
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50);
        builder.Property(e => e.Motivo).HasMaxLength(200);
        builder.Property(e => e.NumeroVenta).HasMaxLength(20);
        builder.Property(e => e.ENcfOriginal).HasMaxLength(13);
        builder.Property(e => e.ClienteNombre).HasMaxLength(150);
        builder.Property(e => e.ClienteDocumento).HasMaxLength(11);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.Ignore(e => e.DesgloseItbis);
        builder.Ignore(e => e.MasDe30Dias);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => e.VentaId);
        builder.HasIndex(e => e.TurnoId);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.DevolucionId);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaDevolucionCajaConfiguracion : IEntityTypeConfiguration<LineaDevolucion>
{
    public void Configure(EntityTypeBuilder<LineaDevolucion> builder)
    {
        builder.ToTable("devolucion_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30);
        builder.Property(e => e.Descripcion).HasMaxLength(200);
        builder.Property(e => e.Unidad).HasMaxLength(10);
        builder.HasIndex(e => e.LineaVentaId);
    }
}

internal sealed class ConduceCajaConfiguracion : IEntityTypeConfiguration<Conduce>
{
    public void Configure(EntityTypeBuilder<Conduce> builder)
    {
        builder.ToTable("conduces");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.NumeroVenta).HasMaxLength(20);
        builder.Property(e => e.CodigoCaja).HasMaxLength(10);
        builder.Property(e => e.ClienteNombre).HasMaxLength(150);
        builder.Property(e => e.Direccion).HasMaxLength(200);
        builder.Property(e => e.Contacto).HasMaxLength(100);
        builder.Property(e => e.Telefono).HasMaxLength(30);
        builder.HasIndex(e => e.VentaId);
        builder.HasIndex(e => e.Numero);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.ConduceId);
        builder.HasMany(e => e.Entregas).WithOne().HasForeignKey(l => l.ConduceId);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Entregas).UsePropertyAccessMode(PropertyAccessMode.Field);
        // La línea de tiempo vive en el servidor (los cambios de estado se hacen en el panel).
        builder.Ignore(e => e.Movimientos);
        builder.Ignore(e => e.IntentosFallidos);
        builder.Ignore(e => e.DespachoCompleto);
    }
}

internal sealed class LineaConduceCajaConfiguracion : IEntityTypeConfiguration<LineaConduce>
{
    public void Configure(EntityTypeBuilder<LineaConduce> builder)
    {
        builder.ToTable("conduce_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30);
        builder.Property(e => e.Descripcion).HasMaxLength(200);
        builder.Property(e => e.Unidad).HasMaxLength(10);
        builder.Ignore(e => e.Pendiente);
        builder.Ignore(e => e.EnCamino);   // el despacho se maneja en el panel
    }
}

internal sealed class EntregaConduceCajaConfiguracion : IEntityTypeConfiguration<EntregaConduce>
{
    public void Configure(EntityTypeBuilder<EntregaConduce> builder)
    {
        builder.ToTable("conduce_entregas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        // Las entregas se registran solo en el panel; la caja no las usa. No se mapean estas columnas
        // para no tocar la base de la caja (sin migración).
        builder.Ignore(e => e.Secuencia);
        builder.Ignore(e => e.Cedula);
    }
}
