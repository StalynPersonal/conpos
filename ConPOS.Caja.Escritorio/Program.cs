using System.Diagnostics;
using System.Runtime.InteropServices;
using ConPOS.Caja.Aplicacion;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Escritorio.Impresion;
using ConPOS.Caja.Infraestructura;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MudBlazor.Services;
using Serilog;
using Serilog.Events;
using Velopack;

namespace ConPOS.Caja.Escritorio;

internal static class Program
{
    // Instancia única por máquina: la caja comparte una sola base SQLite local, así que dos
    // ventanas abiertas a la vez chocarían (turno duplicado, bloqueos de SQLite, numeración).
    private const string NombreMutexInstancia = @"Global\ConPOS.Caja.InstanciaUnica";

    [STAThread]
    private static void Main(string[] args)
    {
        // Debe ir primero: Velopack atiende aquí los eventos de instalación y actualización
        // (se ejecuta de forma breve y sale), antes de comprobar la instancia única.
        VelopackApp.Build().Run();

        // Si ya hay una caja abierta, traerla al frente y salir sin abrir otra.
        using var instancia = new Mutex(initiallyOwned: true, NombreMutexInstancia, out var esNuevaInstancia);
        if (!esNuevaInstancia)
        {
            TraerAlFrenteLaCajaAbierta();
            return;
        }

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

            // Sincronización en segundo plano: nunca bloquea la venta y se detiene al cerrar la caja.
            using var cierre = new CancellationTokenSource();
            var intervalo = TimeSpan.FromSeconds(Math.Max(15, builder.Configuration.GetValue("Caja:IntervaloSincronizacionSegundos", 60)));
            var sincronizacion = Task.Run(() => host.Services.GetRequiredService<IMotorSincronizacion>().EjecutarPeriodicamenteAsync(intervalo, cierre.Token));

            ApplicationConfiguration.Initialize();
            Log.Information("Caja ConPOS iniciada");
            Application.Run(host.Services.GetRequiredService<FormPrincipal>());

            cierre.Cancel();
            sincronizacion.Wait(TimeSpan.FromSeconds(5));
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

    // Busca la ventana de la caja ya abierta y la trae al frente (restaurándola si está minimizada).
    private static void TraerAlFrenteLaCajaAbierta()
    {
        try
        {
            using var actual = Process.GetCurrentProcess();
            var abierta = Process.GetProcessesByName(actual.ProcessName)
                .FirstOrDefault(p => p.Id != actual.Id && p.MainWindowHandle != IntPtr.Zero);
            if (abierta is not null)
            {
                const int SW_RESTORE = 9;
                ShowWindow(abierta.MainWindowHandle, SW_RESTORE);
                SetForegroundWindow(abierta.MainWindowHandle);
                abierta.Dispose();
                return;
            }
        }
        catch
        {
            // Si no se pudo localizar la ventana, al menos avisamos.
        }

        MessageBox.Show(
            "La caja ya está abierta.",
            "ConPOS",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
