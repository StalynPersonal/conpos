using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Terminales;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Contextos;

public sealed class ConPOSDbContext(DbContextOptions<ConPOSDbContext> options) : DbContext(options)
{
    /// <summary>Contador global de cambios: cada alta o modificación de una entidad sincronizable toma el siguiente valor.</summary>
    public const string SecuenciaSincronizacion = "sync_version";

    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<Almacen> Almacenes => Set<Almacen>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Terminal> Terminales => Set<Terminal>();
    public DbSet<CodigoRegistro> CodigosRegistro => Set<CodigoRegistro>();
    public DbSet<RegistroAuditoria> RegistrosAuditoria => Set<RegistroAuditoria>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>(SecuenciaSincronizacion);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ConPOSDbContext).Assembly);
    }
}
