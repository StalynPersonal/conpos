using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Seguridad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class RolConfiguracion : IEntityTypeConfiguration<Rol>
{
    public void Configure(EntityTypeBuilder<Rol> builder)
    {
        builder.ToTable("roles");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(80).IsRequired();
        builder.Property(e => e.Descripcion).HasMaxLength(250);
        builder.HasIndex(e => e.Nombre).IsUnique().HasFilter("eliminado = false");

        builder.Ignore(e => e.Permisos);
        builder.PrimitiveCollection<List<string>>("_permisos").HasColumnName("permisos");
    }
}

internal sealed class UsuarioConfiguracion : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.ToTable("usuarios");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.NombreUsuario).HasMaxLength(50).IsRequired();
        builder.Property(e => e.NombreCompleto).HasMaxLength(150).IsRequired();
        builder.Property(e => e.HashContrasena).HasMaxLength(300).IsRequired();
        builder.Property(e => e.HashPin).HasMaxLength(300);
        builder.Property(e => e.DescuentoMaximo).HasPrecision(5, 2);
        builder.HasIndex(e => e.NombreUsuario).IsUnique();
        builder.HasOne<Rol>().WithMany().HasForeignKey(e => e.RolId).OnDelete(DeleteBehavior.Restrict);
    }
}
