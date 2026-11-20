using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.WebApi.Middlewares;

/// <summary>Recuerda (por aplicación) que ya existe la configuración inicial, para no consultar la base en cada petición.</summary>
internal sealed class EstadoConfiguracionInicial
{
    public volatile bool Configurado;
}

/// <summary>Mientras no exista ningún usuario, todo el panel redirige al asistente de configuración inicial.</summary>
internal sealed class ConfiguracionInicialMiddleware(RequestDelegate siguiente, EstadoConfiguracionInicial estado)
{
    public const string RutaAsistente = "/configuracion-inicial";

    public async Task InvokeAsync(HttpContext http, IConfiguracionInicialService configuracion)
    {
        var ruta = http.Request.Path;
        var esPanel = ruta.StartsWithSegments("/admin") || ruta.StartsWithSegments("/cuenta");

        if (esPanel && !estado.Configurado)
        {
            estado.Configurado = await configuracion.EstaConfiguradoAsync(http.RequestAborted);
            if (!estado.Configurado)
            {
                http.Response.Redirect(RutaAsistente);
                return;
            }
        }

        await siguiente(http);
    }
}
