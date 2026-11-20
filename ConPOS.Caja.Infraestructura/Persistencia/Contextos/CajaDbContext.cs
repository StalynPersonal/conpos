using ConPOS.Caja.Infraestructura.Persistencia.Convertidores;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Seguridad;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia.Contextos;

public sealed class CajaDbContext(DbContextOptions<CajaDbContext> options) : DbContext(options)
{
    public DbSet<ConfiguracionLocal> Configuracion => Set<ConfiguracionLocal>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<RegistroAuditoria> RegistrosAuditoria => Set<RegistroAuditoria>();

    public DbSet<Unidad> Unidades => Set<Unidad>();
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Marca> Marcas => Set<Marca>();
    public DbSet<ListaPrecio> ListasPrecio => Set<ListaPrecio>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<ConversionUnidad> ConversionesUnidad => Set<ConversionUnidad>();
    public DbSet<PrecioProducto> PreciosProducto => Set<PrecioProducto>();

    public DbSet<ExistenciaConocida> ExistenciasConocidas => Set<ExistenciaConocida>();
    public DbSet<MovimientoInventarioLocal> MovimientosInventario => Set<MovimientoInventarioLocal>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.GuardarDecimalesComoEnteros();
        configurationBuilder.GuardarFechasComoTicksUtc();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CajaDbContext).Assembly);
    }
}
