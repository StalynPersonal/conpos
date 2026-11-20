using ConPOS.Caja.Infraestructura.Persistencia.Convertidores;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Seguridad;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia.Contextos;

public sealed class CajaDbContext(DbContextOptions<CajaDbContext> options) : DbContext(options)
{
    public DbSet<ConfiguracionLocal> Configuracion => Set<ConfiguracionLocal>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<RegistroAuditoria> RegistrosAuditoria => Set<RegistroAuditoria>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.GuardarDecimalesComoEnteros();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CajaDbContext).Assembly);
    }
}
