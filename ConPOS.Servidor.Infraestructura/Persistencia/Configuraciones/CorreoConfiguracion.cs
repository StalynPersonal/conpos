using ConPOS.Comun.Dominio.Correo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class ConfiguracionCorreoConfiguracion : IEntityTypeConfiguration<ConfiguracionCorreo>
{
    public void Configure(EntityTypeBuilder<ConfiguracionCorreo> builder)
    {
        builder.ToTable("configuracion_correo");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Servidor).HasMaxLength(150);
        builder.Property(e => e.Usuario).HasMaxLength(150);
        builder.Property(e => e.ContrasenaProtegida).HasMaxLength(1000);
        builder.Property(e => e.Remitente).HasMaxLength(150);
        builder.Property(e => e.NombreRemitente).HasMaxLength(100);
        builder.Ignore(e => e.EstaConfigurada);
    }
}
