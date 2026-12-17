using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class ClienteConfiguracion : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> builder)
    {
        builder.ToTable("clientes");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Documento).HasMaxLength(11);
        builder.Property(e => e.Telefono).HasMaxLength(30);
        builder.Property(e => e.Correo).HasMaxLength(100);
        builder.Property(e => e.Direccion).HasMaxLength(200);
        builder.Property(e => e.TipoComprobante).HasConversion<int>();
        builder.Property(e => e.LimiteCredito).HasPrecision(18, 2);
        builder.Property(e => e.Saldo).HasPrecision(18, 2);
        builder.Property(e => e.SaldoAFavor).HasPrecision(18, 2);
        builder.Ignore(e => e.CreditoDisponible);
        builder.HasIndex(e => e.Documento).IsUnique();
        builder.HasIndex(e => e.Nombre);
        builder.HasOne<ListaPrecio>().WithMany().HasForeignKey(e => e.ListaPrecioId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class EquivalenciaClienteConfiguracion : IEntityTypeConfiguration<EquivalenciaCliente>
{
    public void Configure(EntityTypeBuilder<EquivalenciaCliente> builder)
    {
        builder.ToTable("cliente_equivalencias");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasOne<Cliente>().WithMany().HasForeignKey(e => e.ClienteId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CuentaPorCobrarConfiguracion : IEntityTypeConfiguration<CuentaPorCobrar>
{
    public void Configure(EntityTypeBuilder<CuentaPorCobrar> builder)
    {
        builder.ToTable("cuentas_cobrar");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.NumeroVenta).HasMaxLength(20).IsRequired();
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.Property(e => e.Saldo).HasPrecision(18, 2);
        builder.Property(e => e.PorcentajePuntos).HasPrecision(9, 6);
        builder.HasIndex(e => new { e.ClienteId, e.Estado });
        builder.HasOne<Cliente>().WithMany().HasForeignKey(e => e.ClienteId).OnDelete(DeleteBehavior.Restrict);
        // Sin llave a ventas: la cuenta tiene el Id de la venta a crédito o el de la nota de débito (E33) que la originó.
    }
}

internal sealed class AbonoConfiguracion : IEntityTypeConfiguration<Abono>
{
    public void Configure(EntityTypeBuilder<Abono> builder)
    {
        builder.ToTable("abonos");
        builder.ConfigurarIntegracionErp();
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ClienteNombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Metodo).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Referencia).HasMaxLength(60);
        builder.Property(e => e.FormaPagoNombre).HasMaxLength(60);
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.Property(e => e.SinAplicar).HasPrecision(18, 2);
        builder.HasIndex(e => new { e.TerminalId, e.Numero }).IsUnique();
        builder.HasIndex(e => e.ClienteId);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cliente>().WithMany().HasForeignKey(e => e.ClienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Aplicaciones).WithOne().HasForeignKey(a => a.AbonoId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Aplicaciones).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class AplicacionAbonoConfiguracion : IEntityTypeConfiguration<AplicacionAbono>
{
    public void Configure(EntityTypeBuilder<AplicacionAbono> builder)
    {
        builder.ToTable("abono_aplicaciones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.HasIndex(e => e.CuentaId);
    }
}

internal sealed class CotizacionConfiguracion : IEntityTypeConfiguration<Cotizacion>
{
    public void Configure(EntityTypeBuilder<Cotizacion> builder)
    {
        builder.ToTable("cotizaciones");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.ClienteNombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.ClienteDocumento).HasMaxLength(11);
        builder.Property(e => e.TipoComprobante).HasConversion<int>();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.AnuladaPor).HasMaxLength(50);
        builder.Property(e => e.MotivoAnulacion).HasMaxLength(200);
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        foreach (var monto in new[] { nameof(Cotizacion.Subtotal), nameof(Cotizacion.Descuento), nameof(Cotizacion.Itbis), nameof(Cotizacion.Total) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.Ignore(e => e.DesgloseItbis);
        builder.HasIndex(e => new { e.NumeroCaja, e.Numero }).IsUnique();
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.CotizacionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaCotizacionConfiguracion : IEntityTypeConfiguration<LineaCotizacion>
{
    public void Configure(EntityTypeBuilder<LineaCotizacion> builder)
    {
        builder.ToTable("cotizacion_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Unidad).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Etiqueta).HasMaxLength(50);
        builder.Property(e => e.TasaItbis).HasConversion<int>();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.CantidadBase).HasPrecision(18, 4);
        builder.Property(e => e.DescuentoPorcentaje).HasPrecision(7, 4);
        builder.Property(e => e.PromocionNombre).HasMaxLength(60);
        foreach (var monto in new[] { nameof(LineaCotizacion.PrecioUnitario), nameof(LineaCotizacion.Importe), nameof(LineaCotizacion.Descuento), nameof(LineaCotizacion.Total), nameof(LineaCotizacion.DescuentoPromocion) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }
    }
}

internal sealed class NotaDebitoConfiguracion : IEntityTypeConfiguration<NotaDebito>
{
    public void Configure(EntityTypeBuilder<NotaDebito> builder)
    {
        builder.ToTable("notas_debito");
        builder.ConfigurarAuditable();
        builder.Property(e => e.NumeroVenta).HasMaxLength(20).IsRequired();
        builder.Property(e => e.ENcfOriginal).HasMaxLength(13).IsRequired();
        builder.Property(e => e.ClienteNombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.ClienteDocumento).HasMaxLength(11);
        builder.Property(e => e.Concepto).HasMaxLength(80).IsRequired();
        builder.Property(e => e.Motivo).HasMaxLength(90).IsRequired();
        builder.Property(e => e.Usuario).HasMaxLength(100).IsRequired();
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.TasaItbis).HasConversion<int>();
        foreach (var monto in new[] { nameof(NotaDebito.Subtotal), nameof(NotaDebito.Itbis), nameof(NotaDebito.Total) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.Ignore(e => e.DesgloseItbis);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => e.VentaId);
        builder.HasOne<Venta>().WithMany().HasForeignKey(e => e.VentaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DevolucionConfiguracion : IEntityTypeConfiguration<Devolucion>
{
    public void Configure(EntityTypeBuilder<Devolucion> builder)
    {
        builder.ToTable("devoluciones");
        builder.ConfigurarIntegracionErp();
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50).IsRequired();
        builder.Property(e => e.Motivo).HasMaxLength(200).IsRequired();
        builder.Property(e => e.NumeroVenta).HasMaxLength(20).IsRequired();
        builder.Property(e => e.ENcfOriginal).HasMaxLength(13).IsRequired();
        builder.Property(e => e.ClienteNombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.ClienteDocumento).HasMaxLength(11);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.Property(e => e.FormaReembolso).HasConversion<string>().HasMaxLength(20);
        foreach (var monto in new[] { nameof(Devolucion.Subtotal), nameof(Devolucion.Itbis), nameof(Devolucion.Total) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.Ignore(e => e.DesgloseItbis);
        builder.Ignore(e => e.MasDe30Dias);
        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => e.VentaId);
        builder.HasIndex(e => new { e.TerminalId, e.Numero }).IsUnique();
        builder.HasOne<Venta>().WithMany().HasForeignKey(e => e.VentaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.DevolucionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaDevolucionConfiguracion : IEntityTypeConfiguration<LineaDevolucion>
{
    public void Configure(EntityTypeBuilder<LineaDevolucion> builder)
    {
        builder.ToTable("devolucion_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Unidad).HasMaxLength(10).IsRequired();
        builder.Property(e => e.TasaItbis).HasConversion<int>();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.CantidadBase).HasPrecision(18, 4);
        foreach (var monto in new[] { nameof(LineaDevolucion.PrecioUnitario), nameof(LineaDevolucion.Importe), nameof(LineaDevolucion.Descuento), nameof(LineaDevolucion.Total) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.HasIndex(e => e.LineaVentaId);
    }
}

internal sealed class ConduceConfiguracion : IEntityTypeConfiguration<Conduce>
{
    public void Configure(EntityTypeBuilder<Conduce> builder)
    {
        builder.ToTable("conduces");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.NumeroVenta).HasMaxLength(20).IsRequired();
        builder.Property(e => e.CodigoCaja).HasMaxLength(10);
        builder.Property(e => e.ClienteNombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Destino).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Direccion).HasMaxLength(200);
        builder.Property(e => e.Contacto).HasMaxLength(100);
        builder.Property(e => e.Telefono).HasMaxLength(30);
        builder.HasIndex(e => e.Estado);
        builder.HasIndex(e => e.VentaId);
        builder.HasIndex(e => new { e.CodigoCaja, e.Numero });
        builder.HasOne<Venta>().WithMany().HasForeignKey(e => e.VentaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.ConduceId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Entregas).WithOne().HasForeignKey(l => l.ConduceId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Movimientos).WithOne().HasForeignKey(m => m.ConduceId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Entregas).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Movimientos).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(e => e.IntentosFallidos);
        builder.Ignore(e => e.DespachoCompleto);
    }
}

internal sealed class MovimientoConduceConfiguracion : IEntityTypeConfiguration<MovimientoConduce>
{
    public void Configure(EntityTypeBuilder<MovimientoConduce> builder)
    {
        builder.ToTable("conduce_movimientos");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Usuario).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Detalle).HasMaxLength(1000);
        builder.HasIndex(e => new { e.ConduceId, e.Fecha });
    }
}

internal sealed class LineaConduceConfiguracion : IEntityTypeConfiguration<LineaConduce>
{
    public void Configure(EntityTypeBuilder<LineaConduce> builder)
    {
        builder.ToTable("conduce_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Unidad).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.Entregada).HasPrecision(18, 4);
        builder.Property(e => e.EnCamino).HasPrecision(18, 4);
        builder.Ignore(e => e.Pendiente);
    }
}

internal sealed class EntregaConduceConfiguracion : IEntityTypeConfiguration<EntregaConduce>
{
    public void Configure(EntityTypeBuilder<EntregaConduce> builder)
    {
        builder.ToTable("conduce_entregas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Secuencia);
        builder.Property(e => e.RecibidoPor).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Cedula).HasMaxLength(20);
        builder.Property(e => e.Usuario).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Detalle).HasMaxLength(1000).IsRequired();
    }
}
