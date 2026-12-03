using ConPOS.Comun.Dominio.Documentos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class PoliticaDocumentoConfiguracion : IEntityTypeConfiguration<PoliticaDocumento>
{
    public void Configure(EntityTypeBuilder<PoliticaDocumento> builder)
    {
        builder.ToTable("politicas_documento");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Texto).HasMaxLength(PoliticaDocumento.LargoMaximo).IsRequired();
        builder.HasIndex(e => e.Tipo).IsUnique();
    }
}
