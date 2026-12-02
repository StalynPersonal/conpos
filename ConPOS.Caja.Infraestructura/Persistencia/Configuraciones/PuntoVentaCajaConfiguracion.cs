using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Caja.Infraestructura.Persistencia.Configuraciones;

internal sealed class TurnoCajaConfiguracion : IEntityTypeConfiguration<Turno>
{
    public void Configure(EntityTypeBuilder<Turno> builder)
    {
        builder.ToTable("turnos");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(50);
        builder.Property(e => e.NombreUsuario).HasMaxLength(150);
        builder.Property(e => e.CerradoPor).HasMaxLength(50);
        builder.Property(e => e.MotivoDiferencia).HasMaxLength(300);
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50);
        builder.Property(e => e.CuadradoPor).HasMaxLength(50);
        builder.Property(e => e.CodigoCaja).HasMaxLength(10);
        builder.Ignore(e => e.NumeroTexto);
        builder.Ignore(e => e.Etiqueta);

        // Una caja tiene a lo sumo un turno abierto (índice parcial de SQLite).
        builder.HasIndex(e => e.TerminalId).IsUnique().HasFilter("\"Estado\" = 1").HasDatabaseName("IX_turnos_abierto");
        builder.HasIndex(e => e.AbiertoEn);

        builder.OwnsMany(e => e.Denominaciones, d =>
        {
            d.ToTable("turno_denominaciones");
            d.WithOwner().HasForeignKey("TurnoId");
            d.HasKey(x => x.Id);
            d.Property(x => x.Id).ValueGeneratedNever();
        });
        builder.Navigation(e => e.Denominaciones).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(e => e.CuadreMetodos, m =>
        {
            m.ToTable("turno_cuadre_metodos");
            m.WithOwner().HasForeignKey(x => x.TurnoId);
            m.HasKey(x => x.Id);
            m.Property(x => x.Id).ValueGeneratedNever();
        });
        builder.Navigation(e => e.CuadreMetodos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class MovimientoCajaConfiguracion : IEntityTypeConfiguration<MovimientoCaja>
{
    public void Configure(EntityTypeBuilder<MovimientoCaja> builder)
    {
        builder.ToTable("movimientos_caja");
        builder.HasKey(e => e.Id);
        builder.HasIndex(e => e.SuplidorId);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Motivo).HasMaxLength(300);
        builder.Property(e => e.Usuario).HasMaxLength(50);
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50);
        builder.HasIndex(e => e.TurnoId);
        builder.HasOne<Turno>().WithMany().HasForeignKey(e => e.TurnoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class VentaCajaConfiguracion : IEntityTypeConfiguration<Venta>
{
    public void Configure(EntityTypeBuilder<Venta> builder)
    {
        builder.ToTable("ventas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.Property(e => e.Usuario).HasMaxLength(50);
        builder.Property(e => e.ClienteNombre).HasMaxLength(150);
        builder.Property(e => e.ClienteDocumento).HasMaxLength(11);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Ignore(e => e.DesgloseItbis);
        builder.Ignore(e => e.EsCredito);
        builder.HasIndex(e => e.ClienteId);
        builder.HasIndex(e => e.ENcf).IsUnique();

        // El consecutivo de la caja no se repite: segunda defensa además de la transacción.
        builder.HasIndex(e => new { e.TerminalId, e.Numero }).IsUnique();
        builder.HasIndex(e => e.TurnoId);
        builder.HasIndex(e => e.Fecha);
        builder.HasOne<Turno>().WithMany().HasForeignKey(e => e.TurnoId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(e => e.Lineas).WithOne().HasForeignKey(l => l.VentaId);
        builder.HasMany(e => e.Pagos).WithOne().HasForeignKey(p => p.VentaId);
        builder.Navigation(e => e.Lineas).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Pagos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LineaVentaCajaConfiguracion : IEntityTypeConfiguration<LineaVenta>
{
    public void Configure(EntityTypeBuilder<LineaVenta> builder)
    {
        builder.ToTable("venta_lineas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(30);
        builder.Property(e => e.Descripcion).HasMaxLength(200);
        builder.Property(e => e.Unidad).HasMaxLength(10);
        builder.Property(e => e.Etiqueta).HasMaxLength(50);
        builder.Property(e => e.AutorizadoPor).HasMaxLength(50);
    }
}

internal sealed class PagoVentaCajaConfiguracion : IEntityTypeConfiguration<PagoVenta>
{
    public void Configure(EntityTypeBuilder<PagoVenta> builder)
    {
        builder.ToTable("venta_pagos");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Referencia).HasMaxLength(60);
    }
}

internal sealed class OperacionPendienteConfiguracion : IEntityTypeConfiguration<OperacionPendiente>
{
    public void Configure(EntityTypeBuilder<OperacionPendiente> builder)
    {
        builder.ToTable("operaciones_pendientes");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Tipo).HasMaxLength(30);
        builder.Property(e => e.Error).HasMaxLength(500);
        builder.HasIndex(e => e.Secuencia).IsUnique();
        builder.HasIndex(e => e.Enviada);
    }
}

internal sealed class ComprobanteLocalConfiguracion : IEntityTypeConfiguration<ComprobanteLocal>
{
    public void Configure(EntityTypeBuilder<ComprobanteLocal> builder)
    {
        builder.ToTable("comprobantes_fiscales");
        builder.HasKey(e => e.VentaId);
        builder.Property(e => e.ENcf).HasMaxLength(13);
        builder.Property(e => e.CodigoSeguridad).HasMaxLength(6);
        builder.Property(e => e.Mensajes).HasMaxLength(2000);
        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => e.Estado);
    }
}

internal sealed class SecuenciaLocalConfiguracion : IEntityTypeConfiguration<SecuenciaLocal>
{
    public void Configure(EntityTypeBuilder<SecuenciaLocal> builder)
    {
        builder.ToTable("secuencias_ncf");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Ignore(e => e.Restantes);
        builder.HasIndex(e => new { e.Tipo, e.Vencimiento });
    }
}

internal sealed class CursorSincronizacionConfiguracion : IEntityTypeConfiguration<CursorSincronizacion>
{
    public void Configure(EntityTypeBuilder<CursorSincronizacion> builder)
    {
        builder.ToTable("cursores_sincronizacion");
        builder.HasKey(e => e.Entidad);
        builder.Property(e => e.Entidad).HasMaxLength(40);
    }
}

internal sealed class VentaSuspendidaConfiguracion : IEntityTypeConfiguration<VentaSuspendidaModelo>
{
    public void Configure(EntityTypeBuilder<VentaSuspendidaModelo> builder)
    {
        builder.ToTable("ventas_suspendidas");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(50);
        builder.Property(e => e.Cliente).HasMaxLength(150);
        builder.Property(e => e.Nota).HasMaxLength(100);
    }
}

internal sealed class ParametrosLocalesConfiguracion : IEntityTypeConfiguration<ParametrosLocales>
{
    public void Configure(EntityTypeBuilder<ParametrosLocales> builder)
    {
        builder.ToTable("parametros");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ImpresoraTermica).HasMaxLength(200);
        builder.Property(e => e.ImpresoraCarta).HasMaxLength(200);
        builder.Property(e => e.CarpetaPdf).HasMaxLength(400);
    }
}
