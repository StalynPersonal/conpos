using System.Reflection;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Cada módulo de Minimal APIs registra sus endpoints implementando esta interfaz.</summary>
public interface IEndpointModule
{
    void MapEndpoints(IEndpointRouteBuilder app);
}

public static class EndpointModuleExtensions
{
    public static IEndpointRouteBuilder MapEndpointModules(this IEndpointRouteBuilder app)
    {
        var modulos = Assembly.GetExecutingAssembly()
            .GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IEndpointModule).IsAssignableFrom(t));

        foreach (var tipo in modulos)
        {
            ((IEndpointModule)Activator.CreateInstance(tipo)!).MapEndpoints(app);
        }

        return app;
    }
}
