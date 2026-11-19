using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Aplicacion.Servicios;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ConPOS.Caja.Aplicacion;

public static class DependencyInjection
{
    public static IServiceCollection AddCajaAplicacion(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IEstadoConexionService, EstadoConexionService>();
        services.AddScoped<IMonitorConexion, MonitorConexion>();

        return services;
    }
}
