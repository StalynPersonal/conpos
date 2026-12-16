using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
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
        // (se ejecuta de forma breve y sale), antes de comprobar la instancia única. Al desinstalar
        // borra la caché de WebView2 (si no, quedaría la carpeta "...WebView2" tras desinstalar).
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => BorrarDatosWebView2())
            .Run();

        // Montos como en República Dominicana (1,038.40) aunque Windows esté en otro idioma o región.
        ConPOS.Comun.Dominio.Comun.CulturaDominicana.Aplicar();

        // La caché del navegador embebido (WebView2) va dentro de la ruta que administra Velopack,
        // para que se actualice sin perderse y se elimine al desinstalar la caja.
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", RutaDatosWebView2());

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

            // La base vive en ProgramData (compartida por toda la máquina). Darle escritura a todos los
            // usuarios antes de abrirla: si no, un usuario de Windows distinto al que la creó no puede
            // escribir y la caja se cae con "attempt to write a readonly database".
            AsegurarCarpetaDatosCompartida();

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

    // Otorga al grupo Users permiso de modificación sobre C:\ProgramData\ConPOS\Caja (y lo hereda a sus
    // archivos y subcarpetas: datos, logs, respaldos). Así cualquier usuario de Windows puede operar la
    // caja aunque la base la haya creado otro usuario. Lo aplica quien sea dueño de la carpeta (el primero
    // que la crea); si otro usuario no tiene permiso para cambiar el ACL, se ignora (ya debería estar puesto).
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void AsegurarCarpetaDatosCompartida()
    {
        try
        {
            var raiz = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "ConPOS", "Caja");
            var carpeta = Directory.CreateDirectory(raiz);
            var usuarios = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            var seguridad = carpeta.GetAccessControl();
            seguridad.AddAccessRule(new FileSystemAccessRule(
                usuarios,
                FileSystemRights.Modify | FileSystemRights.Synchronize,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            carpeta.SetAccessControl(seguridad);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "No se pudieron ajustar los permisos de la carpeta de datos compartida; otro usuario de Windows podría no poder escribir la base.");
        }
    }

    // Carpeta de datos de WebView2 (caché del navegador embebido), dentro de %LocalAppData%\ConPOS.Caja
    // (la raíz que instala/desinstala Velopack): así no queda huérfana al desinstalar y sobrevive a las
    // actualizaciones, que solo reemplazan la carpeta "current".
    private static string RutaDatosWebView2() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ConPOS.Caja", "WebView2");

    private static void BorrarDatosWebView2()
    {
        try
        {
            var carpeta = RutaDatosWebView2();
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, recursive: true);
            }
        }
        catch
        {
            // Si la carpeta está en uso no se puede borrar; no es crítico para la desinstalación.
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
