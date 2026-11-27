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
        services.AddSingleton<ISesionCaja, SesionCaja>();
        services.AddScoped<IEstadoConexionService, EstadoConexionService>();
        services.AddScoped<IMonitorConexion, MonitorConexion>();
        services.AddScoped<IRegistroCajaService, RegistroCajaService>();
        services.AddScoped<IAutenticacionLocalService, AutenticacionLocalService>();

        // Punto de venta. La venta en curso y el bloqueo de PIN son únicos por caja.
        services.AddSingleton<IVentaEnCurso, VentaEnCurso>();
        services.AddSingleton<IAutorizacionService, AutorizacionService>();
        services.AddScoped<ITurnoService, TurnoService>();
        services.AddScoped<IPuntoVentaService, PuntoVentaService>();
        services.AddScoped<IGuardiaReloj, GuardiaReloj>();
        services.AddScoped<IVentasSuspendidasService, VentasSuspendidasService>();
        services.AddScoped<IServicioImpresion, ServicioImpresion>();
        services.AddScoped<IConsultasServidor, ConsultasServidor>();
        services.AddScoped<ICobrosService, CobrosService>();
        services.AddScoped<IClientesCajaService, ClientesCajaService>();
        services.AddScoped<ICorreoCaja, CorreoCajaService>();
        services.AddScoped<ICotizacionService, CotizacionService>();
        services.AddScoped<IDevolucionService, DevolucionService>();
        services.AddScoped<IReportesCaja, ReportesCajaService>();
        services.AddScoped<IRespaldosCaja, RespaldosCajaService>();
        services.AddSingleton<IActualizacionesCaja, ActualizacionesCaja>();

        // Sincronización con el servidor (fase 7).
        services.AddSingleton<ICacheTokenServidor, CacheTokenServidor>();
        services.AddSingleton<IMotorSincronizacion, MotorSincronizacion>();
        services.AddScoped<ISincronizacionService, SincronizacionService>();

        return services;
    }
}
