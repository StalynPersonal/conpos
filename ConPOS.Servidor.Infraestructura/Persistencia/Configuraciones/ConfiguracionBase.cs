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

    /// <summary>
    /// Columnas reservadas para un agente externo que subirá el documento a un ERP (SAP): el sistema no las usa ni las
    /// llena. Son propiedades sombra (solo en la base del servidor, no en el dominio ni en las cajas). Al subir bien, el
    /// agente pone enviado_erp en true con la fecha y la referencia del documento en el ERP; si falla, deja el error.
    /// </summary>
    public static void ConfigurarIntegracionErp<T>(this EntityTypeBuilder<T> builder) where T : class
    {
        builder.Property<bool>("EnviadoErp");
        builder.Property<DateTimeOffset?>("FechaEnvioErp");
        builder.Property<string?>("ReferenciaErp").HasMaxLength(100);
        builder.Property<string?>("ErrorErp").HasMaxLength(1000);
        builder.HasIndex("EnviadoErp");
    }

    public static void ConfigurarSincronizable<T>(this EntityTypeBuilder<T> builder) where T : EntidadSincronizable
    {
        builder.ConfigurarAuditable();
        builder.HasIndex(e => e.ChangeVersion);
    }
}
