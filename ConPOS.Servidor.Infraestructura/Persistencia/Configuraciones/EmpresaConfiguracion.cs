using ConPOS.Comun.Dominio.Empresas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Configuraciones;

internal sealed class EmpresaConfiguracion : IEntityTypeConfiguration<Empresa>
{
    public void Configure(EntityTypeBuilder<Empresa> builder)
    {
        builder.ToTable("empresas");
        builder.ConfigurarAuditable();
        builder.Property(e => e.Nombre).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Rnc).HasMaxLength(11).IsRequired();
        builder.Property(e => e.NombreComercial).HasMaxLength(200);
        builder.Property(e => e.Direccion).HasMaxLength(300);
        builder.Property(e => e.Telefono).HasMaxLength(30);
        builder.Property(e => e.Correo).HasMaxLength(150);
        builder.Property(e => e.ToleranciaCierre).HasPrecision(18, 2);
        builder.Property(e => e.PuntosMontoPorPunto).HasPrecision(18, 2);
        builder.Property(e => e.PuntosValorPunto).HasPrecision(18, 2);
        builder.Ignore(e => e.ProgramaPuntos);
    }
}

internal sealed class SucursalConfiguracion : IEntityTypeConfiguration<Sucursal>
{
    public void Configure(EntityTypeBuilder<Sucursal> builder)
    {
        builder.ToTable("sucursales");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Codigo).HasMaxLength(2).IsRequired();
        builder.Property(e => e.Nombre).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Direccion).HasMaxLength(300);
        builder.Property(e => e.Telefono).HasMaxLength(30);
        builder.Property(e => e.Correo).HasMaxLength(150);
    }
}

internal sealed class AlmacenConfiguracion : IEntityTypeConfiguration<Almacen>
{
    public void Configure(EntityTypeBuilder<Almacen> builder)
    {
        builder.ToTable("almacenes");
        builder.ConfigurarSincronizable();
        builder.Property(e => e.Nombre).HasMaxLength(150).IsRequired();
        builder.HasOne<Sucursal>().WithMany().HasForeignKey(e => e.SucursalId).OnDelete(DeleteBehavior.Restrict);
    }
}
