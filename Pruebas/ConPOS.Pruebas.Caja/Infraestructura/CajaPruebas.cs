using ConPOS.Caja.Aplicacion;
using ConPOS.Caja.Infraestructura;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ConPOS.Pruebas.Infraestructura;

/// <summary>Servicios reales de la caja contra una base SQLite temporal.</summary>
public sealed class CajaPruebas : IAsyncDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "conpos-caja-pruebas", Guid.NewGuid().ToString("N"));

    private CajaPruebas(Action<IServiceCollection>? reemplazos, string urlServidor)
    {
        Directory.CreateDirectory(_carpeta);
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Caja:RutaBaseDatos"] = Path.Combine(_carpeta, "caja.db"),
            ["Caja:UrlServidor"] = urlServidor,
        }).Build();

        var servicios = new ServiceCollection();
        servicios.AddLogging(l => l.SetMinimumLevel(LogLevel.Warning));
        servicios.AddCajaAplicacion().AddCajaInfraestructura(configuracion);
        reemplazos?.Invoke(servicios);
        Servicios = servicios.BuildServiceProvider();
    }

    public ServiceProvider Servicios { get; }

    public static async Task<CajaPruebas> CrearAsync(Action<IServiceCollection>? reemplazos = null, string urlServidor = "http://localhost:5080")
    {
        var caja = new CajaPruebas(reemplazos, urlServidor);
        await caja.Servicios.InicializarCajaAsync();
        return caja;
    }

    public T Obtener<T>() where T : notnull => Servicios.CreateScope().ServiceProvider.GetRequiredService<T>();

    public static void Reemplazar<TServicio>(IServiceCollection servicios, TServicio instancia) where TServicio : class
    {
        servicios.RemoveAll<TServicio>();
        servicios.AddSingleton(instancia);
    }

    public async ValueTask DisposeAsync()
    {
        await Servicios.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_carpeta, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
