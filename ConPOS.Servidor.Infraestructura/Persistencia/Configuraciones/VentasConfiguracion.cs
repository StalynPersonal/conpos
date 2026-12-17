using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class TurnoConfiguracion : IEntityTypeConfiguration<Turno>
{
    public void Configure(EntityTypeBuilder<Turno> builder)
    {
        builder.ToTable("turnos");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.NombreUsuario).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.CerradoPor).HasMaxLength(50);
        builder.Property(e => e.MotivoDiferencia).HasMaxLength(300);
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50);
        builder.Property(e => e.CuadradoPor).HasMaxLength(50);
        builder.Property(e => e.CodigoCaja).HasMaxLength(10);
        foreach (var monto in new[] { nameof(Turno.FondoInicial), nameof(Turno.EfectivoEsperado), nameof(Turno.EfectivoContado), nameof(Turno.Diferencia), nameof(Turno.TotalVendido) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.Ignore(e => e.EstaAbierto);
        builder.Ignore(e => e.PendienteDeCuadre);
        builder.Ignore(e => e.NumeroTexto);
        builder.Ignore(e => e.Etiqueta);
        builder.HasIndex(e => new { e.TerminalId, e.AbiertoEn });
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);

        builder.OwnsMany(e => e.Denominaciones, d =>
        {
            d.ToTable("turno_denominaciones");
            d.WithOwner().HasForeignKey("TurnoId");
            d.HasKey(x => x.Id);
            d.Property(x => x.Id).ValueGeneratedNever();
            d.Property(x => x.Valor).HasPrecision(18, 2);
        });
        builder.Navigation(e => e.Denominaciones).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(e => e.CuadreMetodos, m =>
        {
            m.ToTable("turno_cuadre_metodos");
            m.WithOwner().HasForeignKey(x => x.TurnoId);
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
            m.Property(x => x.Metodo).HasConversion<string>().HasMaxLength(20);
            m.Property(x => x.Nombre).HasMaxLength(60);
            foreach (var monto in new[] { nameof(CuadreMetodo.Esperado), nameof(CuadreMetodo.Declarado), nameof(CuadreMetodo.Contado), nameof(CuadreMetodo.Diferencia) })
            {
                m.Property(monto).HasPrecision(18, 2);
            }
        });
        builder.Navigation(e => e.CuadreMetodos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class MovimientoCajaConfiguracion : IEntityTypeConfiguration<MovimientoCaja>
{
    public void Configure(EntityTypeBuilder<MovimientoCaja> builder)
    {
        builder.ToTable("movimientos_caja");
        builder.HasIndex(e => e.SuplidorId);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.Property(e => e.Motivo).HasMaxLength(300).IsRequired();
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50);
        builder.HasIndex(e => e.TurnoId);
        builder.HasOne<Turno>().WithMany().HasForeignKey(e => e.TurnoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VentaConfiguracion : IEntityTypeConfiguration<Venta>
{
    public void Configure(EntityTypeBuilder<Venta> builder)
    {
        builder.ToTable("ventas");
        builder.ConfigurarIntegracionErp();
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.Property(e => e.Usuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.ClienteNombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.ClienteDocumento).HasMaxLength(11);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.PromocionFacturaNombre).HasMaxLength(60);
        builder.Ignore(e => e.DesgloseItbis);
        builder.Ignore(e => e.EsCredito);
        builder.Property(e => e.MontoCredito).HasPrecision(18, 2);
        builder.Property(e => e.PorcentajePuntos).HasPrecision(9, 6);
        builder.HasIndex(e => e.ClienteId);
        foreach (var monto in new[] { nameof(Venta.Subtotal), nameof(Venta.Descuento), nameof(Venta.Itbis), nameof(Venta.Total), nameof(Venta.Cambio) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.HasIndex(e => new { e.TerminalId, e.Numero }).IsUnique();

        // Un e-NCF no se repite nunca (segunda defensa además de la validación al recibir la venta).
        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => e.Fecha);
        builder.HasIndex(e => e.TurnoId);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Turno>().WithMany().HasForeignKey(e => e.TurnoId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.VentaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Pagos).WithOne().HasForeignKey(p => p.VentaId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Pagos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaVentaConfiguracion : IEntityTypeConfiguration<LineaVenta>
{
    public void Configure(EntityTypeBuilder<LineaVenta> builder)
    {
        builder.ToTable("venta_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Unidad).HasMaxLength(10).IsRequired();
        builder.Property(e => e.Etiqueta).HasMaxLength(50);
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50);
        builder.Property(e => e.PromocionNombre).HasMaxLength(60);
        builder.Property(e => e.TasaItbis).HasConversion<int>();
        builder.Property(e => e.Cantidad).HasPrecision(18, 4);
        builder.Property(e => e.CantidadBase).HasPrecision(18, 4);
        builder.Property(e => e.DescuentoPorcentaje).HasPrecision(7, 4);
        builder.HasIndex(e => e.PromocionId);
        foreach (var monto in new[] { nameof(LineaVenta.PrecioUnitario), nameof(LineaVenta.Importe), nameof(LineaVenta.Descuento), nameof(LineaVenta.Total), nameof(LineaVenta.BaseImponible), nameof(LineaVenta.Itbis),
                     nameof(LineaVenta.DescuentoPromocion), nameof(LineaVenta.DescuentoManual), nameof(LineaVenta.DescuentoFactura) })
        {
            builder.Property(monto).HasPrecision(18, 2);
        }

        builder.HasIndex(e => e.ProductoId);
        builder.HasOne<Producto>().WithMany().HasForeignKey(e => e.ProductoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PagoVentaConfiguracion : IEntityTypeConfiguration<PagoVenta>
{
    public void Configure(EntityTypeBuilder<PagoVenta> builder)
    {
        builder.ToTable("venta_pagos");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Metodo).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Monto).HasPrecision(18, 2);
        builder.Property(e => e.Referencia).HasMaxLength(60);
        builder.Property(e => e.FormaPagoNombre).HasMaxLength(60);
    }
}

internal sealed class OperacionRecibidaConfiguracion : IEntityTypeConfiguration<OperacionRecibida>
{
    public void Configure(EntityTypeBuilder<OperacionRecibida> builder)
    {
        builder.ToTable("operaciones_recibidas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Tipo).HasMaxLength(30).IsRequired();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Error).HasMaxLength(500);
        builder.Property(e => e.Datos).HasColumnType("jsonb");
        builder.Property(e => e.ReprocesadaPor).HasMaxLength(100);
        builder.HasIndex(e => new { e.TerminalId, e.Secuencia });
        builder.HasIndex(e => e.Estado);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);
    }
}
