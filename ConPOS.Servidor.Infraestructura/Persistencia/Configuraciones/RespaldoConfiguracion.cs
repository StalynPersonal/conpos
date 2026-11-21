using ConPOS.Comun.Dominio.Respaldos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class ConfiguracionRespaldoConfiguracion : IEntityTypeConfiguration<ConfiguracionRespaldo>
{
    public void Configure(EntityTypeBuilder<ConfiguracionRespaldo> builder)
    {
        builder.ToTable("configuracion_respaldo");
        builder.ConfigurarAuditable();
        builder.Property(e => e.CarpetaPrincipal).HasMaxLength(260);
        builder.Property(e => e.CarpetaSecundaria).HasMaxLength(260);
        builder.Property(e => e.UltimoArchivo).HasMaxLength(260);
        builder.Property(e => e.UltimoError).HasMaxLength(1000);
    }
}
