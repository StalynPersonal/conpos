using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Terminales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class TerminalConfiguracion : IEntityTypeConfiguration<Terminal>
{
    public void Configure(EntityTypeBuilder<Terminal> builder)
    {
        builder.ToTable("terminales");
        builder.ConfigurarAuditable();
        builder.Property(e => e.NombreEquipo).HasMaxLength(100).IsRequired();
        builder.Property(e => e.VersionApp).HasMaxLength(30).IsRequired();
        builder.Property(e => e.HashSecreto).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.ModoPos).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ModoPos.Clasico);
        builder.Property(e => e.RegistradaPor).HasMaxLength(100);
        builder.Ignore(e => e.EstaActiva);
        builder.HasIndex(e => e.Numero).IsUnique();
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(e => e.SucursalId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CodigoRegistroConfiguracion : IEntityTypeConfiguration<CodigoRegistro>
{
    public void Configure(EntityTypeBuilder<CodigoRegistro> builder)
    {
        builder.ToTable("codigos_registro");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Codigo).HasMaxLength(9).IsRequired();
        builder.Property(e => e.NumeroEnSucursal).HasDefaultValue(1);
        builder.Property(e => e.GeneradoPor).HasMaxLength(100).HasDefaultValue(string.Empty);
        builder.HasIndex(e => e.Codigo).IsUnique();
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(e => e.SucursalId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RegistroAuditoriaConfiguracion : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> builder)
    {
        builder.ToTable("registros_auditoria");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Usuario).HasMaxLength(100);
        builder.Property(e => e.Operacion).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Entidad).HasMaxLength(100).IsRequired();
        builder.Property(e => e.ValoresAnteriores).HasColumnType("jsonb");
        builder.Property(e => e.ValoresNuevos).HasColumnType("jsonb");
        builder.Property(e => e.Motivo).HasMaxLength(500);
        builder.HasIndex(e => e.Fecha);
        builder.HasIndex(e => new { e.Entidad, e.EntidadId });
    }
}
