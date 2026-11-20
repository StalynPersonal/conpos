using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Terminales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class RangoSecuenciaConfiguracion : IEntityTypeConfiguration<RangoSecuencia>
{
    public void Configure(EntityTypeBuilder<RangoSecuencia> builder)
    {
        builder.ToTable("rangos_secuencia");
        builder.ConfigurarAuditable();

        // El tipo se guarda como su código DGII (31, 32…): lo usa el SELECT … FOR UPDATE de la asignación.
        builder.Property(e => e.Tipo).HasConversion<int>();
        builder.Ignore(e => e.Cantidad);
        builder.Ignore(e => e.Asignadas);
        builder.Ignore(e => e.Disponibles);
        builder.HasIndex(e => new { e.Tipo, e.Desde }).IsUnique();
    }
}

internal sealed class AsignacionSecuenciaConfiguracion : IEntityTypeConfiguration<AsignacionSecuencia>
{
    public void Configure(EntityTypeBuilder<AsignacionSecuencia> builder)
    {
        builder.ToTable("asignaciones_secuencia");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Tipo).HasConversion<int>();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.ConciliadaPor).HasMaxLength(100);
        builder.Ignore(e => e.Cantidad);
        builder.Ignore(e => e.RestantesConocidas);
        builder.Ignore(e => e.LibresParaAnular);

        builder.HasIndex(e => e.SolicitudId).IsUnique();
        builder.HasIndex(e => new { e.TerminalId, e.Tipo, e.Desde });
        builder.HasIndex(e => e.Estado);
        builder.HasOne<RangoSecuencia>().WithMany().HasForeignKey(e => e.RangoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ParametroSecuenciaConfiguracion : IEntityTypeConfiguration<ParametroSecuencia>
{
    public void Configure(EntityTypeBuilder<ParametroSecuencia> builder)
    {
        builder.ToTable("parametros_secuencia");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Tipo).HasConversion<int>();

        // Un solo valor general (sin caja) y uno por caja para cada tipo.
        builder.HasIndex(e => new { e.Tipo, e.TerminalId }).IsUnique().AreNullsDistinct(false);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Cascade);
    }
}
