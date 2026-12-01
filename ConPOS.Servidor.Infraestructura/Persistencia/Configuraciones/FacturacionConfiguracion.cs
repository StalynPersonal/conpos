using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Terminales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class ComprobanteFiscalConfiguracion : IEntityTypeConfiguration<ComprobanteFiscal>
{
    public void Configure(EntityTypeBuilder<ComprobanteFiscal> builder)
    {
        builder.ToTable("comprobantes_fiscales");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.ENcf).HasMaxLength(13).IsRequired();
        builder.Property(e => e.Tipo).HasConversion<int>();
        builder.Property(e => e.Xml).IsRequired();
        builder.Property(e => e.CodigoSeguridad).HasMaxLength(6).IsRequired();
        builder.Property(e => e.MontoTotal).HasPrecision(18, 2);
        builder.Property(e => e.RncComprador).HasMaxLength(11);
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.TrackId).HasMaxLength(100);
        builder.Property(e => e.Mensajes).HasMaxLength(ComprobanteFiscal.LargoMensajes);
        builder.Ignore(e => e.EsFinal);

        builder.HasIndex(e => e.ENcf).IsUnique();
        builder.HasIndex(e => new { e.Estado, e.ProximoIntento });
        builder.HasIndex(e => new { e.Estado, e.ExportadoEn });   // pendientes de archivar a disco
        builder.HasIndex(e => e.TerminalId);
        builder.HasOne<Terminal>().WithMany().HasForeignKey(e => e.TerminalId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConfiguracionFiscalConfiguracion : IEntityTypeConfiguration<ConfiguracionFiscal>
{
    public void Configure(EntityTypeBuilder<ConfiguracionFiscal> builder)
    {
        builder.ToTable("configuracion_fiscal");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Ambiente).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.HuellaCertificado).HasMaxLength(64);
    }
}

internal sealed class AnulacionSecuenciaConfiguracion : IEntityTypeConfiguration<AnulacionSecuencia>
{
    public void Configure(EntityTypeBuilder<AnulacionSecuencia> builder)
    {
        builder.ToTable("anulaciones_secuencia");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Tipo).HasConversion<int>();
        builder.Property(e => e.Motivo).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Estado).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Mensajes).HasMaxLength(ComprobanteFiscal.LargoMensajes);
        builder.Ignore(e => e.Cantidad);
        builder.HasIndex(e => new { e.Estado, e.ProximoIntento });
    }
}
