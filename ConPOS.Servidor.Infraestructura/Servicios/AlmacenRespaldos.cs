using System.Diagnostics;
using System.Globalization;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ConPOS.Servidor.Infraestructura.Servicios;

/// <summary>
/// Respaldos en disco. La base se respalda con pg_dump (formato personalizado, se restaura con pg_restore), con la misma
/// conexión que usa el servidor; la clave va por la variable PGPASSWORD, nunca en la línea de comandos.
/// </summary>
internal sealed class AlmacenRespaldos(ConPOSDbContext db, IConfiguration configuracion) : IAlmacenRespaldos
{
    private const string PatronServidor = "conpos-*.dump";
    private static readonly TimeSpan TiempoMaximo = TimeSpan.FromMinutes(30);
    private static readonly System.Text.UTF8Encoding Utf8SinBom = new(encoderShouldEmitUTF8Identifier: false);

    public void GuardarTexto(string ruta, string contenido)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, contenido, Utf8SinBom);
    }

    public void AgregarLinea(string ruta, string encabezado, string linea)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        if (!File.Exists(ruta))
        {
            File.AppendAllText(ruta, encabezado + Environment.NewLine, Utf8SinBom);
        }

        File.AppendAllText(ruta, linea + Environment.NewLine, Utf8SinBom);
    }

    public string CarpetaPredeterminada { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ConPOS", "Servidor", "respaldos");

    public string? RutaPgDump => BuscarEjecutable("pg_dump", configuracion["Respaldos:RutaPgDump"]);

    public string? RutaPgRestore => BuscarEjecutable("pg_restore", configuracion["Respaldos:RutaPgRestore"]);

    public async Task<ArchivoRespaldoDto> RespaldarBaseAsync(string carpeta, DateTimeOffset fecha, CancellationToken cancellationToken)
    {
        var pgDump = RutaPgDump ?? throw new InvalidOperationException(
            "No se encontró pg_dump.exe. Instale las herramientas de PostgreSQL o indique su ruta en Respaldos:RutaPgDump.");
        var conexion = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        Directory.CreateDirectory(carpeta);

        var nombre = $"conpos-{fecha.ToOffset(HoraDominicana.Desfase):yyyyMMdd-HHmmss}.dump";
        var destino = Path.Combine(carpeta, nombre);
        var parcial = destino + ".parcial";

        var inicio = new ProcessStartInfo(pgDump)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argumento in new[]
                 {
                     "--format=custom", "--no-owner", "--no-privileges", "--file", parcial,
                     "--host", conexion.Host ?? "localhost", "--port", conexion.Port.ToString(CultureInfo.InvariantCulture),
                     "--username", conexion.Username ?? "postgres", "--dbname", conexion.Database ?? "conpos",
                 })
        {
            inicio.ArgumentList.Add(argumento);
        }

        inicio.Environment["PGPASSWORD"] = conexion.Password ?? string.Empty;
        inicio.Environment["PGCONNECT_TIMEOUT"] = "15";

        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se pudo iniciar pg_dump.");
        var errores = proceso.StandardError.ReadToEndAsync(cancellationToken);
        _ = proceso.StandardOutput.ReadToEndAsync(cancellationToken);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TiempoMaximo);
        try
        {
            await proceso.WaitForExitAsync(limite.Token);
        }
        catch (OperationCanceledException)
        {
            proceso.Kill(entireProcessTree: true);
            File.Delete(parcial);
            throw new InvalidOperationException("pg_dump no terminó a tiempo.");
        }

        if (proceso.ExitCode != 0 || !File.Exists(parcial))
        {
            File.Delete(parcial);
            throw new InvalidOperationException($"pg_dump terminó con error: {(await errores).Trim()}");
        }

        File.Move(parcial, destino, overwrite: true);
        return Archivo(carpeta, destino, null);
    }

    public async Task RestaurarBaseAsync(string archivo, CancellationToken cancellationToken)
    {
        if (!File.Exists(archivo))
        {
            throw new InvalidOperationException("El archivo de respaldo no existe.");
        }

        var pgRestore = RutaPgRestore ?? throw new InvalidOperationException(
            "No se encontró pg_restore.exe. Instale las herramientas de PostgreSQL o indique su ruta en Respaldos:RutaPgRestore.");
        var conexion = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());

        var inicio = new ProcessStartInfo(pgRestore)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argumento in new[]
                 {
                     // Una sola transacción: si algo falla, la base queda intacta. --clean reemplaza lo que haya.
                     "--clean", "--if-exists", "--no-owner", "--no-privileges", "--single-transaction",
                     "--host", conexion.Host ?? "localhost", "--port", conexion.Port.ToString(CultureInfo.InvariantCulture),
                     "--username", conexion.Username ?? "postgres", "--dbname", conexion.Database ?? "conpos",
                     archivo,
                 })
        {
            inicio.ArgumentList.Add(argumento);
        }

        inicio.Environment["PGPASSWORD"] = conexion.Password ?? string.Empty;
        inicio.Environment["PGCONNECT_TIMEOUT"] = "15";
        // Si no logra el bloqueo exclusivo (otra consulta en curso) en 20 s, aborta sin dejar la base a medias.
        inicio.Environment["PGOPTIONS"] = "-c lock_timeout=20000";

        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se pudo iniciar pg_restore.");
        var errores = proceso.StandardError.ReadToEndAsync(cancellationToken);
        _ = proceso.StandardOutput.ReadToEndAsync(cancellationToken);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TiempoMaximo);
        try
        {
            await proceso.WaitForExitAsync(limite.Token);
        }
        catch (OperationCanceledException)
        {
            proceso.Kill(entireProcessTree: true);
            throw new InvalidOperationException("pg_restore no terminó a tiempo.");
        }

        if (proceso.ExitCode != 0)
        {
            throw new InvalidOperationException($"pg_restore terminó con error: {(await errores).Trim()}");
        }

        // El respaldo puede ser de una versión anterior: dejamos el esquema al día aplicando las migraciones pendientes.
        await db.Database.MigrateAsync(cancellationToken);
    }

    public void Copiar(string archivo, string carpetaDestino)
    {
        Directory.CreateDirectory(carpetaDestino);
        var destino = Path.Combine(carpetaDestino, Path.GetFileName(archivo));
        File.Copy(archivo, destino + ".parcial", overwrite: true);
        File.Move(destino + ".parcial", destino, overwrite: true);
    }

    public int Depurar(string carpeta, int dias, DateTimeOffset ahora)
    {
        if (!Directory.Exists(carpeta))
        {
            return 0;
        }

        var limite = ahora.UtcDateTime.AddDays(-dias);
        var borrados = 0;
        foreach (var archivo in new DirectoryInfo(carpeta).GetFiles(PatronServidor).Where(f => f.LastWriteTimeUtc < limite))
        {
            archivo.Delete();
            borrados++;
        }

        return borrados;
    }

    public IReadOnlyList<ArchivoRespaldoDto> ListarServidor(string carpeta) =>
        Directory.Exists(carpeta)
            ? Directory.GetFiles(carpeta, PatronServidor).Select(f => Archivo(carpeta, f, null)).OrderByDescending(a => a.Fecha).ToList()
            : [];

    public IReadOnlyList<ArchivoRespaldoDto> ListarCajas(string carpeta)
    {
        var cajas = Path.Combine(carpeta, "cajas");
        if (!Directory.Exists(cajas))
        {
            return [];
        }

        return Directory.GetDirectories(cajas, "caja-*")
            .SelectMany(d => Directory.GetFiles(d, "*.db").Select(f =>
                Archivo(carpeta, f, int.TryParse(Path.GetFileName(d)["caja-".Length..], out var n) ? n : null)))
            .OrderBy(a => a.NumeroCaja).ThenByDescending(a => a.Fecha)
            .ToList();
    }

    public async Task<ArchivoRespaldoDto> GuardarCajaAsync(
        string carpeta, int numeroCaja, DateTimeOffset fecha, Stream contenido, int conservar, CancellationToken cancellationToken)
    {
        var carpetaCaja = Path.Combine(carpeta, "cajas", $"caja-{numeroCaja}");
        Directory.CreateDirectory(carpetaCaja);
        var destino = Path.Combine(carpetaCaja, $"caja-{numeroCaja}-{fecha.ToOffset(HoraDominicana.Desfase):yyyyMMdd-HHmmss-fff}.db");
        await using (var archivo = File.Create(destino + ".parcial"))
        {
            await contenido.CopyToAsync(archivo, cancellationToken);
        }

        File.Move(destino + ".parcial", destino, overwrite: true);
        foreach (var viejo in Directory.GetFiles(carpetaCaja, "*.db").OrderByDescending(f => f, StringComparer.Ordinal).Skip(conservar))
        {
            File.Delete(viejo);
        }

        return Archivo(carpeta, destino, numeroCaja);
    }

    private static ArchivoRespaldoDto Archivo(string carpeta, string ruta, int? numeroCaja)
    {
        var info = new FileInfo(ruta);
        return new ArchivoRespaldoDto(Path.GetRelativePath(carpeta, ruta), info.FullName, info.LastWriteTimeUtc, info.Length, numeroCaja);
    }

    /// <summary>Configuración, PATH o la versión más nueva instalada en Archivos de programa\PostgreSQL.</summary>
    internal static string? BuscarEjecutable(string nombre, string? configurada)
    {
        if (!string.IsNullOrWhiteSpace(configurada))
        {
            return File.Exists(configurada) ? configurada : null;
        }

        var ejecutable = OperatingSystem.IsWindows() ? $"{nombre}.exe" : nombre;
        foreach (var carpeta in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidato = Path.Combine(carpeta.Trim(), ejecutable);
            if (File.Exists(candidato))
            {
                return candidato;
            }
        }

        var postgres = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
        return Directory.Exists(postgres)
            ? Directory.GetDirectories(postgres)
                .Select(d => (Version: decimal.TryParse(Path.GetFileName(d), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : -1, Ruta: Path.Combine(d, "bin", ejecutable)))
                .Where(x => x.Version >= 0 && File.Exists(x.Ruta))
                .OrderByDescending(x => x.Version)
                .Select(x => x.Ruta)
                .FirstOrDefault()
            : null;
    }
}
