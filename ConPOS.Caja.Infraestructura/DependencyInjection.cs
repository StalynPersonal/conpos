using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Configuracion;
using ConPOS.Caja.Infraestructura.Impresion;
using ConPOS.Caja.Infraestructura.Persistencia;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Caja.Infraestructura.Seguridad;
using ConPOS.Caja.Infraestructura.Servicios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ConPOS.Caja.Infraestructura;

public static class DependencyInjection
{
    public static IServiceCollection AddCajaInfraestructura(this IServiceCollection services, IConfiguration configuracion)
    {
        services.Configure<OpcionesCaja>(configuracion.GetSection(OpcionesCaja.Seccion));

        services.AddDbContextFactory<CajaDbContext>((proveedor, opciones) =>
        {
            var ruta = proveedor.GetRequiredService<IOptions<OpcionesCaja>>().Value.RutaBaseDatosEfectiva;
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            opciones.UseSqlite($"Data Source={ruta}").AddInterceptors(new FuncionesSqliteInterceptor());
        });

        // Sin límite en el HttpClient: ClienteServidorHttp pone el tiempo de espera de cada llamada (la subida del respaldo tarda más).
        services.AddHttpClient<IClienteServidor, ClienteServidorHttp>(http => http.Timeout = Timeout.InfiniteTimeSpan);

        services.AddSingleton<IProtectorDatos, ProtectorDatosDpapi>();
        services.AddSingleton<IUbicacionServidor, UbicacionServidor>();
        services.AddSingleton<IAlmacenLocal, AlmacenLocal>();
        services.AddSingleton<ICatalogoLocal, CatalogoLocal>();
        services.AddSingleton<IPoliticasLocales, PoliticasLocales>();
        services.AddSingleton<IInventarioLocal, InventarioLocal>();
        services.AddSingleton<IInformacionCaja, InformacionCaja>();
        services.AddSingleton<IActualizadorAplicacion, ActualizadorVelopack>();

        services.AddSingleton<IPosLocal, PosLocal>();
        services.AddSingleton<IParametrosLocales, ParametrosLocalesSqlite>();
        services.AddSingleton<IAlmacenSincronizacion, AlmacenSincronizacion>();
        services.AddSingleton<IConsultasLocales, ConsultasLocales>();
        services.AddSingleton<IRespaldoLocal, RespaldoLocalSqlite>();
        services.AddSingleton<IExploradorArchivos, ExploradorArchivosWindows>();
        services.AddSingleton<IHerramientasSistema, HerramientasSistema>();
        services.AddSingleton<ISecuenciasLocales, SecuenciasLocales>();
        services.AddSingleton<IClientesLocales, ClientesLocales>();
        services.AddSingleton<IVentasSuspendidasLocal, VentasSuspendidasLocal>();

        // Facturación electrónica: firma con el certificado de la caja (almacén de Windows).
        services.AddSingleton<ConPOS.Comun.Fiscal.Firma.IProveedorCertificados, ConPOS.Comun.Fiscal.Firma.AlmacenCertificadosWindows>();
        services.AddSingleton<ComprobantesFiscalesLocal>();
        services.AddSingleton<IComprobantesFiscales>(p => p.GetRequiredService<ComprobantesFiscalesLocal>());
        services.AddSingleton<ICertificadosCaja>(p => p.GetRequiredService<ComprobantesFiscalesLocal>());
        services.AddSingleton<IImpresoraTermica, ImpresoraTermicaWindows>();
        // La aplicación de escritorio lo reemplaza por la impresión con GDI+ (carta y PDF).
        services.AddSingleton<IImpresoraPaginas, ImpresoraPaginasNoDisponible>();

        return services;
    }

    /// <summary>
    /// Al arrancar la caja: crea o actualiza la base SQLite (migraciones) y toma la dirección
    /// del servidor guardada en el registro.
    /// </summary>
    public static async Task InicializarCajaAsync(this IServiceProvider servicios, CancellationToken cancellationToken = default)
    {
        var fabrica = servicios.GetRequiredService<IDbContextFactory<CajaDbContext>>();
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);

        var url = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => c.UrlServidor).FirstOrDefaultAsync(cancellationToken);
        if (Uri.TryCreate(url, UriKind.Absolute, out var servidor))
        {
            servicios.GetRequiredService<IUbicacionServidor>().Establecer(servidor);
        }
    }
}
