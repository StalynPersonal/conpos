using ConPOS.Caja.Aplicacion;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Escritorio.Impresion;
using ConPOS.Caja.Infraestructura;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MudBlazor.Services;
using Serilog;
using Serilog.Events;
using Velopack;

namespace ConPOS.Caja.Escritorio;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Debe ir primero: Velopack atiende aquí los eventos de instalación y actualización.
        VelopackApp.Build().Run();

        var rutaLogs = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "ConPOS", "Caja", "logs", "caja-.log");

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            // Sin servidor, HttpClient registraría una traza completa en cada verificación.
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
            // EF Core registraría cada comando SQL.
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .WriteTo.File(rutaLogs, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
            .CreateLogger();

        try
        {
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                Args = args,
                ContentRootPath = AppContext.BaseDirectory,
            });

            builder.Services.AddSerilog();
            builder.Services.AddWindowsFormsBlazorWebView();
#if DEBUG
            builder.Services.AddBlazorWebViewDeveloperTools();
#endif
            builder.Services.AddMudServices();
            builder.Services
                .AddCajaAplicacion()
                .AddCajaInfraestructura(builder.Configuration);
            // Carta y PDF con GDI+ (reemplaza el servicio sin interfaz gráfica de la infraestructura).
            builder.Services.AddSingleton<IImpresoraPaginas, ImpresoraPaginasGdi>();
            builder.Services.AddSingleton<FormPrincipal>();

            using var host = builder.Build();

            // Base SQLite local: crear o actualizar antes de mostrar la ventana.
            host.Services.InicializarCajaAsync().GetAwaiter().GetResult();

            ApplicationConfiguration.Initialize();
            Log.Information("Caja ConPOS iniciada");
            Application.Run(host.Services.GetRequiredService<FormPrincipal>());
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "La caja se cerró por un error no controlado");
            MessageBox.Show(
                "Ocurrió un error inesperado y la caja debe cerrarse. Los detalles quedaron en el registro.",
                "ConPOS",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
