using ConPOS.Comun.Dominio.Documentos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class ComentarioDocumentoConfiguracion : IEntityTypeConfiguration<ComentarioDocumento>
{
    public void Configure(EntityTypeBuilder<ComentarioDocumento> builder)
    {
        builder.ToTable("comentarios_documento");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Texto).HasMaxLength(500).IsRequired();
        builder.HasIndex(e => new { e.Tipo, e.DocumentoId, e.Secuencia }).IsUnique();
    }
}
