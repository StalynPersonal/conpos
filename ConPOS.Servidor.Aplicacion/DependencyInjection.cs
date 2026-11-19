using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Aplicacion.Servicios;
using FluentValidation;
using Mapster;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ConPOS.Servidor.Aplicacion;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var ensamblado = typeof(DependencyInjection).Assembly;

        TypeAdapterConfig.GlobalSettings.Scan(ensamblado);
        services.AddMapster();
        services.AddValidatorsFromAssembly(ensamblado);

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ISistemaService, SistemaService>();

        return services;
    }
}
