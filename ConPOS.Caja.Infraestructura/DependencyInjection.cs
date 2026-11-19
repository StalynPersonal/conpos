using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Configuracion;
using ConPOS.Caja.Infraestructura.Servicios;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ConPOS.Caja.Infraestructura;

public static class DependencyInjection
{
    public static IServiceCollection AddCajaInfraestructura(this IServiceCollection services, IConfiguration configuracion)
    {
        services.Configure<OpcionesCaja>(configuracion.GetSection(OpcionesCaja.Seccion));

        services.AddHttpClient<IClienteServidor, ClienteServidorHttp>((proveedor, http) =>
        {
            var opciones = proveedor.GetRequiredService<IOptions<OpcionesCaja>>().Value;
            http.BaseAddress = new Uri(opciones.UrlServidor);
            http.Timeout = TimeSpan.FromSeconds(opciones.TiempoEsperaSegundos);
        });

        services.AddSingleton<IInformacionCaja, InformacionCaja>();
        services.AddSingleton<IActualizadorAplicacion, ActualizadorVelopack>();

        // Fase 3: DbContext SQLite local y migraciones.
        return services;
    }
}
