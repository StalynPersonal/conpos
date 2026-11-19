using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Servicios;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Servidor.Infraestructura;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuracion)
    {
        services.Configure<OpcionesSistema>(configuracion.GetSection(OpcionesSistema.Seccion));
        services.AddSingleton<IInformacionSistema, InformacionSistema>();

        // Fase 3: DbContext PostgreSQL, repositorios y migraciones.
        return services;
    }
}
