using System.Security.Cryptography;
using ConPOS.Comun.Dominio.Licencias;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Comun.Fiscal.Firma;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ConPOS.Pruebas.Infraestructura;

/// <summary>
/// Servidor ConPOS real en memoria contra una base PostgreSQL temporal (se crea con las migraciones
/// y se borra al terminar). El servidor y el usuario se toman de la cadena del appsettings.json del servidor (o de la
/// variable de entorno ConnectionStrings__PostgresPruebas); el nombre de la base lo pone cada prueba.
/// </summary>
public sealed class ServidorPruebas : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminUsuario = "admin";
    public const string AdminContrasena = "Admin12345";

    private readonly string _baseDatos = $"conpos_prueba_{Guid.NewGuid():N}";
    private readonly string _cadenaBase;
    private readonly string _clavePrivada;
    private readonly string _clavePublica;
    private readonly string _carpetaTemporal = Path.Combine(Path.GetTempPath(), "conpos-pruebas", Guid.NewGuid().ToString("N"));

    public ServidorPruebas()
    {
        // La misma cadena del appsettings.json del servidor (se copia junto a las pruebas); cada clase usa su propia base
        // temporal. Otra se puede indicar con la variable de entorno ConnectionStrings__PostgresPruebas.
        var configuracion = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();

        _cadenaBase = new[] { configuracion.GetConnectionString("PostgresPruebas"), configuracion.GetConnectionString("ConPOS") }
            .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))
            ?? throw new InvalidOperationException(
                "Configure ConnectionStrings:ConPOS en el appsettings.json de ConPOS.Servidor.WebApi con un PostgreSQL de pruebas.");

        (_clavePrivada, _clavePublica) = ArchivoLicencia.GenerarClaves();
        Directory.CreateDirectory(_carpetaTemporal);
    }

    public string CadenaConexion => new NpgsqlConnectionStringBuilder(_cadenaBase) { Database = _baseDatos }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuracion) => configuracion.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:ConPOS"] = CadenaConexion,
            ["Licencia:ClavePublica"] = _clavePublica,
            ["Licencia:Ruta"] = Path.Combine(_carpetaTemporal, "licencia.conpos"),
            ["Seguridad:ClaveJwt"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
            ["Actualizaciones:Ruta"] = Path.Combine(_carpetaTemporal, "actualizaciones"),
            // El envío a la DGII lo ejecutan las pruebas a mano (y contra la DGII falsa).
            ["Fiscal:EnvioAutomatico"] = "false",
            ["Respaldos:Automatico"] = "false",
            // Nada de las pruebas va a C:\ProgramData\ConPOS: los registros quedan en la carpeta temporal de esta prueba.
            ["Serilog:WriteTo:1:Args:path"] = Path.Combine(_carpetaTemporal, "logs", "servidor-.log"),
        }));
        builder.ConfigureTestServices(servicios =>
        {
            servicios.RemoveAll<IFiscalGateway>();
            servicios.AddSingleton<IFiscalGateway>(Dgii);
            servicios.RemoveAll<IProveedorCertificados>();
            servicios.AddSingleton<IProveedorCertificados>(CertificadoServidor);
            servicios.RemoveAll<ICorreoSaliente>();
            servicios.AddSingleton<ICorreoSaliente>(Correos);

            // Para simular un error técnico: el repositorio de movimientos de caja falla mientras FallaTecnicaEnMovimientos sea true.
            var original = servicios.Single(d => d.ServiceType == typeof(ConPOS.Comun.Dominio.Repositorios.IMovimientoCajaRepository));
            servicios.Remove(original);
            servicios.AddScoped<ConPOS.Comun.Dominio.Repositorios.IMovimientoCajaRepository>(sp => new MovimientosFalibles(
                (ConPOS.Comun.Dominio.Repositorios.IMovimientoCajaRepository)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!), this));
        });
    }

    /// <summary>Mientras sea true, guardar un movimiento de caja lanza un error técnico (no de negocio).</summary>
    public bool FallaTecnicaEnMovimientos { get; set; }

    /// <summary>Correo saliente simulado: guarda lo que se habría enviado.</summary>
    public CorreoFalso Correos { get; } = new();

    /// <summary>DGII simulada que usa el servidor de pruebas.</summary>
    public DgiiFalsa Dgii { get; } = new();

    /// <summary>Certificado del servidor (autofirmado, en memoria).</summary>
    public CertificadosPrueba CertificadoServidor { get; } = new("Servidor ConPOS Pruebas");

    /// <summary>Licencia firmada con la clave de pruebas (el servidor de pruebas confía en ella).</summary>
    public string EmitirLicencia(int cajas, DateOnly? venceEn = null, string rnc = "101000000", string cliente = "Ferretería de Pruebas") =>
        ArchivoLicencia.Firmar(
            new DatosLicencia(Guid.NewGuid().ToString(), cliente, rnc, cajas, DateOnly.FromDateTime(DateTime.Today), venceEn),
            _clavePrivada);

    public async Task ConfigurarAsync()
    {
        await EjecutarAsync<IConfiguracionInicialService>(s => s.ConfigurarAsync(new ConfiguracionInicialDto(
            "Ferretería de Pruebas SRL", "101-00000-0", "Ferretería Pruebas", "Calle 1", "809-000-0000",
            "Principal", "Administrador de Pruebas", AdminUsuario, AdminContrasena), CancellationToken.None));
    }

    /// <summary>Registra un rango grande del tipo si todavía no hay ninguno (las pruebas de una clase comparten la base).</summary>
    public async Task AsegurarRangoAsync(ConPOS.Comun.Dominio.Fiscal.TipoComprobanteFiscal tipo, long hasta = 1_000_000)
    {
        var rangos = await EjecutarAsync<ISecuenciaService, IReadOnlyList<RangoDto>>(s => s.ListarRangosAsync(CancellationToken.None));
        if (!rangos.Any(r => r.Tipo == tipo))
        {
            await EjecutarAsync<ISecuenciaService, Guid>(s => s.RegistrarRangoAsync(
                new RegistrarRangoDto(tipo, 1, hasta, DateOnly.FromDateTime(DateTime.Today.AddYears(1))), CancellationToken.None));
        }
    }

    /// <summary>
    /// Provisiona a mano los tramos de una caja, como hace el administrador en "Cajas y comprobantes" (la caja
    /// ya no pide secuencias sola, flujo 3.12). Reparte un bloque contiguo del pool por cada tipo; omite los que
    /// no tienen rango registrado. Por omisión, los comprobantes que la caja usa desde el inicio (E32, E31, E34).
    /// </summary>
    public async Task AsignarSecuenciasInicialesAsync(Guid terminalId, params ConPOS.Comun.Dominio.Fiscal.TipoComprobanteFiscal[] tipos)
    {
        tipos = tipos.Length > 0
            ? tipos
            :
            [
                ConPOS.Comun.Dominio.Fiscal.TipoComprobanteFiscal.Consumo,
                ConPOS.Comun.Dominio.Fiscal.TipoComprobanteFiscal.CreditoFiscal,
                ConPOS.Comun.Dominio.Fiscal.TipoComprobanteFiscal.NotaCredito,
            ];

        await EjecutarAsync<ISecuenciaService>(async s =>
        {
            foreach (var tipo in tipos)
            {
                // El servidor reparte el siguiente bloque contiguo del tipo; si no hay rango, devuelve un error que aquí se ignora.
                await s.SolicitarAsync(terminalId, new SolicitudSecuenciaDto(Guid.NewGuid(), tipo, 0), CancellationToken.None);
            }
        });
    }

    public async Task ConfigurarSiFaltaAsync()
    {
        CreateClient(); // arranca el servidor y aplica las migraciones
        if (!await EjecutarAsync<IConfiguracionInicialService, bool>(s => s.EstaConfiguradoAsync(CancellationToken.None)))
        {
            await ConfigurarAsync();

            // Los respaldos (también los que suben las cajas) van a la carpeta temporal, no a C:\ProgramData\ConPOS.
            await EjecutarAsync<IRespaldoService>(s => s.GuardarConfiguracionAsync(
                new GuardarConfiguracionRespaldoDto(true, new TimeOnly(23, 0), Path.Combine(_carpetaTemporal, "respaldos"), null, 30), CancellationToken.None));
        }
    }

    /// <summary>Cliente HTTP con la sesión del administrador iniciada (cookie).</summary>
    public async Task<HttpClient> CrearClienteAdminAsync()
    {
        await ConfigurarSiFaltaAsync();
        var cliente = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        var respuesta = await cliente.PostAsync("/cuenta/entrar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["usuario"] = AdminUsuario,
            ["contrasena"] = AdminContrasena,
            ["returnUrl"] = "/admin",
        }));
        return respuesta.Headers.Location?.OriginalString == "/admin"
            ? cliente
            : throw new InvalidOperationException("No se pudo iniciar sesión como administrador en el servidor de pruebas.");
    }

    public async Task EjecutarAsync<TServicio>(Func<TServicio, Task> accion) where TServicio : notnull
    {
        await using var alcance = Services.CreateAsyncScope();
        await accion(alcance.ServiceProvider.GetRequiredService<TServicio>());
    }

    public async Task<TResultado> EjecutarAsync<TServicio, TResultado>(Func<TServicio, Task<TResultado>> accion) where TServicio : notnull
    {
        await using var alcance = Services.CreateAsyncScope();
        return await accion(alcance.ServiceProvider.GetRequiredService<TServicio>());
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();

        NpgsqlConnection.ClearAllPools();
        await using var conexion = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_cadenaBase) { Database = "postgres" }.ConnectionString);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_baseDatos}\" WITH (FORCE)", conexion);
        await comando.ExecuteNonQueryAsync();

        try
        {
            Directory.Delete(_carpetaTemporal, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>ICorreoSaliente de pruebas: no envía nada, guarda los mensajes con la configuración usada.</summary>
public sealed class CorreoFalso : ICorreoSaliente
{
    public List<(DatosSmtp Smtp, MensajeCorreo Mensaje)> Enviados { get; } = [];

    public Task EnviarAsync(DatosSmtp smtp, MensajeCorreo mensaje, CancellationToken cancellationToken)
    {
        lock (Enviados)
        {
            Enviados.Add((smtp, mensaje));
        }

        return Task.CompletedTask;
    }
}

/// <summary>Repositorio de movimientos de caja que falla a pedido (prueba de operaciones apartadas por error técnico).</summary>
internal sealed class MovimientosFalibles(ConPOS.Comun.Dominio.Repositorios.IMovimientoCajaRepository real, ServidorPruebas servidor)
    : ConPOS.Comun.Dominio.Repositorios.IMovimientoCajaRepository
{
    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken) => real.ExisteAsync(id, cancellationToken);

    public void Agregar(ConPOS.Comun.Dominio.Turnos.MovimientoCaja movimiento)
    {
        if (servidor.FallaTecnicaEnMovimientos)
        {
            throw new InvalidOperationException("Falla técnica simulada al guardar el movimiento.");
        }

        real.Agregar(movimiento);
    }
}
