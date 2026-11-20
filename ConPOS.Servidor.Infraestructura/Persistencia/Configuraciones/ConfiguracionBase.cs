using ConPOS.Comun.Dominio.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal static class ConfiguracionBase
{
    public static void ConfigurarAuditable<T>(this EntityTypeBuilder<T> builder) where T : EntidadAuditable
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.CreadoPor).HasMaxLength(100);
        builder.Property(e => e.ModificadoPor).HasMaxLength(100);
    }

    public static void ConfigurarSincronizable<T>(this EntityTypeBuilder<T> builder) where T : EntidadSincronizable
    {
        builder.ConfigurarAuditable();
        builder.HasIndex(e => e.ChangeVersion);
    }
}
