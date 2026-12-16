using ConPOS.Servidor.Aplicacion;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura;
using ConPOS.Servidor.WebApi.Extensiones;
using Microsoft.Extensions.Hosting.WindowsServices;
using Serilog;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateLogger();

try
{
    // Montos como en República Dominicana (1,038.40) en el panel, sin depender del idioma o la región de Windows.
    ConPOS.Comun.Dominio.Comun.CulturaDominicana.Aplicar();

    // Como servicio de Windows el directorio de trabajo es System32: usar la carpeta del ejecutable.
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
    });

    builder.Host.UseWindowsService(opciones => opciones.ServiceName = "ConPOS.Servidor");
    builder.Services.AddSerilog((servicios, configuracion) => configuracion
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(servicios));

    builder.Services
        .AddApplication()
        .AddInfrastructure(builder.Configuration)
        .AddServiciosDelPanel()
        .AddPresentation();

    // Envío de comprobantes a la DGII en segundo plano (las pruebas lo apagan y lo ejecutan a mano).
    if (builder.Configuration.GetValue("Fiscal:EnvioAutomatico", true))
    {
        builder.Services.AddHostedService<ConPOS.Servidor.WebApi.Servicios.EnvioFiscalWorker>();
    }

    // Respaldo diario de la base y vencimiento de los puntos de fidelidad cada hora (las pruebas lo apagan).
    if (builder.Configuration.GetValue("Respaldos:Automatico", true))
    {
        builder.Services.AddHostedService<ConPOS.Servidor.WebApi.Servicios.RespaldoWorker>();
        builder.Services.AddHostedService<ConPOS.Servidor.WebApi.Servicios.PuntosWorker>();
    }

    var app = builder.Build();

    if (app.Configuration.GetValue("BaseDatos:MigrarAlIniciar", true))
    {
        await app.Services.AplicarMigracionesAsync();

        // Unidades, listas de precios y categoría base (solo si faltan).
        await using var alcance = app.Services.CreateAsyncScope();
        await alcance.ServiceProvider.GetRequiredService<IDatosBaseService>().AsegurarAsync(CancellationToken.None);
    }

    app.UsePresentation();
    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "El servidor ConPOS se detuvo por un error no controlado");
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program;
