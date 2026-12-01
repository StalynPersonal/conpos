using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Seguridad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Caja.Infraestructura.Persistencia.Configuraciones;

internal sealed class ConfiguracionLocalConfiguracion : IEntityTypeConfiguration<ConfiguracionLocal>
{
    public void Configure(EntityTypeBuilder<ConfiguracionLocal> builder)
    {
        builder.ToTable("configuracion");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.EmpresaNombre).HasMaxLength(200);
        builder.Property(e => e.EmpresaRnc).HasMaxLength(11);
        builder.Property(e => e.SucursalNombre).HasMaxLength(150);
        builder.Property(e => e.CodigoCaja).HasMaxLength(4);
        builder.Property(e => e.UrlServidor).HasMaxLength(300);
    }
}

internal sealed class RolCajaConfiguracion : IEntityTypeConfiguration<Rol>
{
    public void Configure(EntityTypeBuilder<Rol> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Nombre).HasMaxLength(80);
        builder.Ignore(e => e.Permisos);
        builder.PrimitiveCollection<List<string>>("_permisos").HasColumnName("permisos");
    }
}

internal sealed class UsuarioCajaConfiguracion : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.ToTable("usuarios");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.NombreUsuario).HasMaxLength(50);
        builder.Property(e => e.NombreCompleto).HasMaxLength(150);
        builder.Property(e => e.DescuentoMaximo).HasPrecision(5, 2);
        builder.HasIndex(e => e.NombreUsuario);
    }
}

internal sealed class RegistroAuditoriaCajaConfiguracion : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> builder)
    {
        builder.ToTable("registros_auditoria");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Operacion).HasMaxLength(40);
        builder.Property(e => e.Entidad).HasMaxLength(100);
        builder.HasIndex(e => e.Fecha);
    }
}
