using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Fiscal.Firma;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Fiscal;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using ConPOS.Servidor.Infraestructura.Persistencia.Interceptores;
using ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;
using ConPOS.Servidor.Infraestructura.Servicios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Servidor.Infraestructura;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuracion)
    {
        services.Configure<OpcionesSistema>(configuracion.GetSection(OpcionesSistema.Seccion));
        services.Configure<OpcionesLicencia>(configuracion.GetSection(OpcionesLicencia.Seccion));
        services.AddSingleton<IInformacionSistema, InformacionSistema>();
        services.AddSingleton<IProveedorLicencia, ProveedorLicencia>();

        services.AddScoped<InterceptorAuditoria>();
        services.AddDbContext<ConPOSDbContext>((proveedor, opciones) =>
        {
            var cadena = configuracion.GetConnectionString("ConPOS");
            if (string.IsNullOrWhiteSpace(cadena))
            {
                throw new InvalidOperationException(
                    "Falta la cadena de conexión 'ConnectionStrings:ConPOS' en appsettings.json.");
            }

            // El servidor va en SSD (requisito). Con el valor de fábrica (4, pensado para discos mecánicos) PostgreSQL prefiere
            // recorrer toda la tabla antes que usar los índices de trigramas: buscar "pintura" en 50,000 productos tardaba
            // ~85 ms en vez de ~13 ms. Se pone por conexión para no depender de la configuración del PostgreSQL del cliente.
            var conexion = new Npgsql.NpgsqlConnectionStringBuilder(cadena);
            if (conexion.Options?.Contains("random_page_cost", StringComparison.OrdinalIgnoreCase) != true)
            {
                conexion.Options = $"{conexion.Options} -c random_page_cost=1.1".Trim();
            }

            cadena = conexion.ConnectionString;
            opciones
                .UseNpgsql(cadena, npgsql => npgsql.MigrationsAssembly(typeof(ConPOSDbContext).Assembly.FullName))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(proveedor.GetRequiredService<InterceptorAuditoria>());
        });

        services.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajo>();
        services.AddScoped<IEmpresaRepository, EmpresaRepository>();
        services.AddScoped<ISucursalRepository, SucursalRepository>();
        services.AddScoped<IAlmacenRepository, AlmacenRepository>();
        services.AddScoped<IRolRepository, RolRepository>();
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<ITerminalRepository, TerminalRepository>();
        services.AddScoped<ICodigoRegistroRepository, CodigoRegistroRepository>();
        services.AddScoped<IAuditoriaRepository, AuditoriaRepository>();
        services.AddScoped<IUnidadRepository, UnidadRepository>();
        services.AddScoped<ICategoriaRepository, CategoriaRepository>();
        services.AddScoped<IMarcaRepository, MarcaRepository>();
        services.AddScoped<IMotivoDevolucionRepository, MotivoDevolucionRepository>();
        services.AddScoped<IFormaPagoRepository, FormaPagoRepository>();
        services.AddScoped<IListaPrecioRepository, ListaPrecioRepository>();
        services.AddScoped<IProductoRepository, ProductoRepository>();
        services.AddScoped<IProductoImagenRepository, ProductoImagenRepository>();
#pragma warning disable CA1416 // El servidor es un servicio de Windows: GDI+ (System.Drawing) siempre está disponible.
        services.AddSingleton<ConPOS.Servidor.Aplicacion.Interfaces.IProcesadorImagen, ProcesadorImagenGdi>();
#pragma warning restore CA1416
        services.AddScoped<ITransaccion, Transaccion>();
        services.AddScoped<IInventarioRepository, InventarioRepository>();
        services.AddScoped<IConteoRepository, ConteoRepository>();
        services.AddScoped<ITransferenciaRepository, TransferenciaRepository>();
        services.AddScoped<IAlmacenConsultaRepository, AlmacenConsultaRepository>();
        services.AddScoped<IVentaRepository, VentaRepository>();
        services.AddScoped<ITurnoRepository, TurnoRepository>();
        services.AddScoped<IMovimientoCajaRepository, MovimientoCajaRepository>();
        services.AddScoped<ISincronizacionRepository, SincronizacionRepository>();
        services.AddScoped<ISecuenciaRepository, SecuenciaRepository>();
        services.AddScoped<IFacturacionRepository, FacturacionRepository>();
        services.AddScoped<IClienteRepository, ClienteRepository>();
        services.AddScoped<ICuentaPorCobrarRepository, CuentaPorCobrarRepository>();
        services.AddScoped<IAbonoRepository, AbonoRepository>();
        services.AddScoped<ICotizacionRepository, CotizacionRepository>();
        services.AddScoped<IDevolucionRepository, DevolucionRepository>();
        services.AddScoped<INotaDebitoRepository, NotaDebitoRepository>();
        services.AddScoped<IConduceRepository, ConduceRepository>();
        services.AddScoped<IComentarioDocumentoRepository, ComentarioDocumentoRepository>();
        services.AddScoped<IPoliticaDocumentoRepository, PoliticaDocumentoRepository>();
        services.AddScoped<IComprasRepository, ComprasRepository>();
        services.AddScoped<ConPOS.Servidor.Aplicacion.Interfaces.IConsultasReportes, ConsultasReportes>();
        services.AddScoped<ConPOS.Servidor.Aplicacion.Interfaces.ICuadresConsulta, CuadresConsulta>();
        services.AddScoped<IRespaldoRepository, RespaldoRepository>();
        services.AddScoped<IConfiguracionCorreoRepository, ConfiguracionCorreoRepository>();
        services.AddSingleton<ConPOS.Servidor.Aplicacion.Interfaces.ICorreoSaliente, Servicios.CorreoSmtp>();
        services.AddScoped<IPromocionRepository, PromocionRepository>();
        services.AddScoped<ConPOS.Servidor.Aplicacion.Interfaces.IAlmacenRespaldos, Servicios.AlmacenRespaldos>();

        // Facturación electrónica: certificados del almacén de Windows y servicios web de la DGII.
        services.AddSingleton<IProveedorCertificados, AlmacenCertificadosWindows>();
        services.AddSingleton<IDocumentosFiscalesServidor, DocumentosFiscalesServidor>();
        services.AddHttpClient<IFiscalGateway, DgiiGateway>(http => http.Timeout = TimeSpan.FromSeconds(60));

        return services;
    }

    /// <summary>Crea la base de datos si no existe y aplica las migraciones pendientes.</summary>
    public static async Task AplicarMigracionesAsync(this IServiceProvider servicios, CancellationToken cancellationToken = default)
    {
        await using var alcance = servicios.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}
