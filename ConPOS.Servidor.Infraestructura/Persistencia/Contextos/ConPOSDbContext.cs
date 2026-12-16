using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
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

    public DbSet<Unidad> Unidades => Set<Unidad>();
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Marca> Marcas => Set<Marca>();
    public DbSet<MotivoDevolucion> MotivosDevolucion => Set<MotivoDevolucion>();
    public DbSet<Comun.Dominio.Ventas.FormaPago> FormasPago => Set<Comun.Dominio.Ventas.FormaPago>();
    public DbSet<ListaPrecio> ListasPrecio => Set<ListaPrecio>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<ConversionUnidad> ConversionesUnidad => Set<ConversionUnidad>();
    public DbSet<ComponenteKit> ComponentesKit => Set<ComponenteKit>();
    public DbSet<CodigoBarrasAlterno> CodigosBarrasAlternos => Set<CodigoBarrasAlterno>();
    public DbSet<ProductoImagen> ProductoImagenes => Set<ProductoImagen>();
    public DbSet<PrecioProducto> PreciosProducto => Set<PrecioProducto>();

    public DbSet<Existencia> Existencias => Set<Existencia>();
    public DbSet<MovimientoInventario> MovimientosInventario => Set<MovimientoInventario>();
    public DbSet<ConteoInventario> ConteosInventario => Set<ConteoInventario>();
    public DbSet<Transferencia> Transferencias => Set<Transferencia>();

    public DbSet<Turno> Turnos => Set<Turno>();
    public DbSet<MovimientoCaja> MovimientosCaja => Set<MovimientoCaja>();
    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<OperacionRecibida> OperacionesRecibidas => Set<OperacionRecibida>();

    public DbSet<RangoSecuencia> RangosSecuencia => Set<RangoSecuencia>();
    public DbSet<AsignacionSecuencia> AsignacionesSecuencia => Set<AsignacionSecuencia>();
    public DbSet<ParametroSecuencia> ParametrosSecuencia => Set<ParametroSecuencia>();

    public DbSet<ComprobanteFiscal> ComprobantesFiscales => Set<ComprobanteFiscal>();
    public DbSet<ConfiguracionFiscal> ConfiguracionesFiscales => Set<ConfiguracionFiscal>();
    public DbSet<AnulacionSecuencia> AnulacionesSecuencia => Set<AnulacionSecuencia>();

    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<EquivalenciaCliente> EquivalenciasCliente => Set<EquivalenciaCliente>();
    public DbSet<CuentaPorCobrar> CuentasCobrar => Set<CuentaPorCobrar>();
    public DbSet<Abono> Abonos => Set<Abono>();
    public DbSet<Cotizacion> Cotizaciones => Set<Cotizacion>();
    public DbSet<Devolucion> Devoluciones => Set<Devolucion>();
    public DbSet<NotaDebito> NotasDebito => Set<NotaDebito>();
    public DbSet<Conduce> Conduces => Set<Conduce>();
    public DbSet<Comun.Dominio.Compras.Suplidor> Suplidores => Set<Comun.Dominio.Compras.Suplidor>();
    public DbSet<Comun.Dominio.Compras.OrdenCompra> OrdenesCompra => Set<Comun.Dominio.Compras.OrdenCompra>();
    public DbSet<Comun.Dominio.Compras.RecepcionCompra> RecepcionesCompra => Set<Comun.Dominio.Compras.RecepcionCompra>();
    public DbSet<Comun.Dominio.Compras.CuentaPorPagar> CuentasPagar => Set<Comun.Dominio.Compras.CuentaPorPagar>();
    public DbSet<Comun.Dominio.Compras.PagoSuplidor> PagosSuplidor => Set<Comun.Dominio.Compras.PagoSuplidor>();
    public DbSet<Comun.Dominio.Compras.NotaSuplidor> NotasSuplidor => Set<Comun.Dominio.Compras.NotaSuplidor>();
    public DbSet<Comun.Dominio.Compras.CategoriaGasto> CategoriasGasto => Set<Comun.Dominio.Compras.CategoriaGasto>();
    public DbSet<Comun.Dominio.Compras.Gasto> Gastos => Set<Comun.Dominio.Compras.Gasto>();
    public DbSet<Comun.Dominio.Promociones.Promocion> Promociones => Set<Comun.Dominio.Promociones.Promocion>();
    public DbSet<Comun.Dominio.Respaldos.ConfiguracionRespaldo> ConfiguracionesRespaldo => Set<Comun.Dominio.Respaldos.ConfiguracionRespaldo>();
    public DbSet<Comun.Dominio.Correo.ConfiguracionCorreo> ConfiguracionesCorreo => Set<Comun.Dominio.Correo.ConfiguracionCorreo>();
    public DbSet<Comun.Dominio.Documentos.ComentarioDocumento> ComentariosDocumento => Set<Comun.Dominio.Documentos.ComentarioDocumento>();
    public DbSet<Comun.Dominio.Documentos.PoliticaDocumento> PoliticasDocumento => Set<Comun.Dominio.Documentos.PoliticaDocumento>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>(SecuenciaSincronizacion);

        // Trigramas: la búsqueda por parte del nombre o del código (ILIKE '%...%') usa índice en catálogos grandes.
        modelBuilder.HasPostgresExtension("pg_trgm");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ConPOSDbContext).Assembly);
    }
}
