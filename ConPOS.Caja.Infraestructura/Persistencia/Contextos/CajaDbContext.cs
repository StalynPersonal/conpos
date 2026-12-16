using ConPOS.Caja.Infraestructura.Persistencia.Convertidores;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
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
    public DbSet<MotivoDevolucion> MotivosDevolucion => Set<MotivoDevolucion>();
    public DbSet<Comun.Dominio.Ventas.FormaPago> FormasPago => Set<Comun.Dominio.Ventas.FormaPago>();
    public DbSet<ConPOS.Comun.Dominio.Documentos.PoliticaDocumento> PoliticasDocumento => Set<ConPOS.Comun.Dominio.Documentos.PoliticaDocumento>();
    public DbSet<ListaPrecio> ListasPrecio => Set<ListaPrecio>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<ConversionUnidad> ConversionesUnidad => Set<ConversionUnidad>();
    public DbSet<ComponenteKit> ComponentesKit => Set<ComponenteKit>();
    public DbSet<CodigoBarrasAlterno> CodigosBarrasAlternos => Set<CodigoBarrasAlterno>();
    public DbSet<ProductoImagen> ProductoImagenes => Set<ProductoImagen>();
    public DbSet<PrecioProducto> PreciosProducto => Set<PrecioProducto>();

    public DbSet<ExistenciaConocida> ExistenciasConocidas => Set<ExistenciaConocida>();
    public DbSet<MovimientoInventarioLocal> MovimientosInventario => Set<MovimientoInventarioLocal>();

    public DbSet<Turno> Turnos => Set<Turno>();
    public DbSet<MovimientoCaja> MovimientosCaja => Set<MovimientoCaja>();
    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<LineaVenta> LineasVenta => Set<LineaVenta>();
    public DbSet<PagoVenta> PagosVenta => Set<PagoVenta>();
    public DbSet<OperacionPendiente> OperacionesPendientes => Set<OperacionPendiente>();
    public DbSet<ParametrosLocales> Parametros => Set<ParametrosLocales>();
    public DbSet<CursorSincronizacion> Cursores => Set<CursorSincronizacion>();
    public DbSet<SecuenciaLocal> SecuenciasNcf => Set<SecuenciaLocal>();
    public DbSet<ComprobanteLocal> Comprobantes => Set<ComprobanteLocal>();

    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<CuentaPorCobrar> CuentasCobrar => Set<CuentaPorCobrar>();
    public DbSet<Abono> Abonos => Set<Abono>();
    public DbSet<Cotizacion> Cotizaciones => Set<Cotizacion>();
    public DbSet<Devolucion> Devoluciones => Set<Devolucion>();
    public DbSet<Conduce> Conduces => Set<Conduce>();
    public DbSet<Promocion> Promociones => Set<Promocion>();
    public DbSet<VentaSuspendidaModelo> VentasSuspendidas => Set<VentaSuspendidaModelo>();
    public DbSet<ConPOS.Comun.Dominio.Compras.Suplidor> Suplidores => Set<ConPOS.Comun.Dominio.Compras.Suplidor>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.GuardarDecimalesComoEnteros();
        configurationBuilder.GuardarFechasComoTicksUtc();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CajaDbContext).Assembly);
        modelBuilder.HasDbFunction(typeof(FuncionesSqlite).GetMethod(nameof(FuncionesSqlite.Plano))!).HasName(FuncionesSqlite.NombrePlano);
    }
}
