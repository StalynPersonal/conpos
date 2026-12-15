using System.Reflection;
using System.Runtime.ExceptionServices;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ConPOS.Servidor.WebApi.Extensiones;

/// <summary>Marca el alcance de un circuito de Blazor (una pestaña del panel abierta).</summary>
public sealed class MarcaCircuito
{
    public bool EsCircuito { get; set; }
}

internal sealed class MarcadorCircuito(MarcaCircuito marca) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        marca.EsCircuito = true;
        return Task.CompletedTask;
    }
}

/// <summary>
/// En el panel, cada llamada async a un servicio de aplicación corre en su propio alcance (su propio DbContext),
/// igual que una petición de la API.
/// <para>
/// Sin esto, el DbContext vivía todo el circuito (horas): dos consultas a la vez de una misma página chocaban
/// (la tabla se quedaba en "Buscando..."), se leían entidades viejas que otra caja ya había cambiado, y lo que dejaba
/// una operación fallida en memoria se guardaba con la siguiente.
/// </para>
/// <para>
/// Fuera de un circuito (API, trabajos en segundo plano, pruebas) la llamada va directa al servicio del alcance actual,
/// como siempre; así un servicio que llama a otro dentro de una operación comparte su DbContext y su transacción.
/// </para>
/// </summary>
public class ServicioDelPanel : DispatchProxy
{
    private static readonly MethodInfo LlamarGenerico = typeof(ServicioDelPanel)
        .GetMethod(nameof(EnAlcanceNuevoAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private IServiceProvider _alcance = null!;
    private Type _implementacion = null!;
    private MarcaCircuito _marca = null!;
    private object? _real;

    internal static object Crear(Type interfaz, Type implementacion, IServiceProvider alcance)
    {
        var proxy = (ServicioDelPanel)Create(interfaz, typeof(ServicioDelPanel));
        proxy._alcance = alcance;
        proxy._implementacion = implementacion;
        proxy._marca = alcance.GetRequiredService<MarcaCircuito>();
        return proxy;
    }

    /// <summary>La implementación del alcance donde se resolvió el envoltorio (se crea al primer uso).</summary>
    private object Real => _real ??= _alcance.GetRequiredService(_implementacion);

    protected override object? Invoke(MethodInfo? metodo, object?[]? argumentos)
    {
        ArgumentNullException.ThrowIfNull(metodo);
        var retorno = metodo.ReturnType;

        if (!_marca.EsCircuito || !typeof(Task).IsAssignableFrom(retorno))
        {
            // API, segundo plano, pruebas, o método síncrono (cálculo en memoria): directo.
            return Llamar(Real, metodo, argumentos);
        }

        if (retorno == typeof(Task))
        {
            return EnAlcanceNuevoAsync<bool>(metodo, argumentos, sinResultado: true);
        }

        var tipo = retorno.GetGenericArguments()[0];
        return LlamarGenerico.MakeGenericMethod(tipo).Invoke(this, [metodo, argumentos, false]);
    }

    private async Task<T> EnAlcanceNuevoAsync<T>(MethodInfo metodo, object?[]? argumentos, bool sinResultado)
    {
        await using var operacion = _alcance.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        CopiarUsuario(operacion.ServiceProvider);

        var tarea = (Task)Llamar(operacion.ServiceProvider.GetRequiredService(_implementacion), metodo, argumentos)!;
        await tarea;
        return sinResultado ? default! : ((Task<T>)tarea).Result;
    }

    /// <summary>El alcance nuevo no conoce al usuario del circuito: se le pasa para la auditoría (quién hizo qué).</summary>
    private void CopiarUsuario(IServiceProvider destino)
    {
        if (_alcance.GetService<AuthenticationStateProvider>() is not { } origen
            || destino.GetService<AuthenticationStateProvider>() is not IHostEnvironmentAuthenticationStateProvider nuevo)
        {
            return;
        }

        try
        {
            nuevo.SetAuthenticationState(origen.GetAuthenticationStateAsync());
        }
        catch (InvalidOperationException)
        {
            // El circuito todavía no tiene usuario: la operación corre como anónima, igual que antes.
        }
    }

    /// <summary>Llama al servicio y relanza su excepción original (DominioException, ValidationException...).</summary>
    private static object? Llamar(object real, MethodInfo metodo, object?[]? argumentos)
    {
        try
        {
            return metodo.Invoke(real, argumentos);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
}

public static class ServiciosDelPanelExtensiones
{
    /// <summary>
    /// Envuelve los servicios de aplicación (<c>I…Service</c> de <c>ConPOS.Servidor.Aplicacion.Interfaces</c>, scoped)
    /// con <see cref="ServicioDelPanel"/>. Llamar después de AddApplication y AddInfrastructure.
    /// </summary>
    public static IServiceCollection AddServiciosDelPanel(this IServiceCollection services)
    {
        services.AddScoped<MarcaCircuito>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CircuitHandler, MarcadorCircuito>());
        var espacio = typeof(IProductoService).Namespace;

        for (var i = 0; i < services.Count; i++)
        {
            var registro = services[i];
            if (registro.Lifetime != ServiceLifetime.Scoped || registro.IsKeyedService || !registro.ServiceType.IsInterface
                || registro.ServiceType.Namespace != espacio || !registro.ServiceType.Name.EndsWith("Service", StringComparison.Ordinal)
                || registro.ImplementationType is not { } implementacion)
            {
                continue;
            }

            var interfaz = registro.ServiceType;
            // La implementación queda registrada por su clase: el contenedor la crea y la libera como siempre.
            services[i] = ServiceDescriptor.Scoped(implementacion, implementacion);
            services.Add(ServiceDescriptor.Scoped(interfaz, proveedor => ServicioDelPanel.Crear(interfaz, implementacion, proveedor)));
        }

        return services;
    }
}
