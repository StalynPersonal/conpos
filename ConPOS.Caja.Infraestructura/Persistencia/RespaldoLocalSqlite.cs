using System.Globalization;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Configuracion;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// Respaldos de caja.db en la carpeta "respaldos" junto a la carpeta de datos. Se nombran caja-N-AAAAMMDD-HHMMSS.db; los
/// ya subidos al servidor llevan al lado un archivo ".subido".
/// </summary>
internal sealed class RespaldoLocalSqlite(IDbContextFactory<CajaDbContext> fabrica, IOptions<OpcionesCaja> opciones) : IRespaldoLocal
{
    private const string Marca = ".subido";
    private static readonly SemaphoreSlim UnoALaVez = new(1, 1);

    private string RutaBase => Path.GetFullPath(opciones.Value.RutaBaseDatosEfectiva);

    /// <summary>
    /// Junto a la carpeta de datos: si la base está en ProgramData/ConPOS/Caja/datos, los respaldos van a ProgramData/ConPOS/Caja/respaldos. Si no está
    /// en una carpeta "datos", los respaldos van dentro de su propia carpeta.
    /// </summary>
    public string Carpeta
    {
        get
        {
            var datos = Path.GetDirectoryName(RutaBase)!;
            return string.Equals(Path.GetFileName(datos), "datos", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(Path.GetDirectoryName(datos)!, "respaldos")
                : Path.Combine(datos, "respaldos");
        }
    }

    public async Task<RespaldoLocalDto> CrearAsync(DateTimeOffset fecha, string? sufijo, CancellationToken cancellationToken)
    {
        await UnoALaVez.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Carpeta);
            int numero;
            await using (var db = await fabrica.CreateDbContextAsync(cancellationToken))
            {
                numero = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => c.NumeroCaja).FirstOrDefaultAsync(cancellationToken);
            }

            var nombre = $"caja-{numero}-{fecha.ToOffset(HoraDominicana.Desfase):yyyyMMdd-HHmmss-fff}{(sufijo is null ? "" : "-" + sufijo)}.db";
            var destino = Path.Combine(Carpeta, nombre);
            var parcial = destino + ".parcial";

            // API de respaldo en línea de SQLite: copia consistente aunque haya escrituras en curso.
            await using (var origen = new SqliteConnection($"Data Source={RutaBase}"))
            await using (var copia = new SqliteConnection($"Data Source={parcial};Pooling=False"))
            {
                await origen.OpenAsync(cancellationToken);
                await copia.OpenAsync(cancellationToken);
                origen.BackupDatabase(copia);
            }

            File.Move(parcial, destino, overwrite: true);
            return Leer(destino);
        }
        finally
        {
            UnoALaVez.Release();
        }
    }

    public IReadOnlyList<RespaldoLocalDto> Listar() =>
        Directory.Exists(Carpeta)
            ? Directory.GetFiles(Carpeta, "caja-*.db").Select(Leer).OrderByDescending(r => r.Fecha).ToList()
            : [];

    public void Conservar(int cantidad)
    {
        foreach (var viejo in Listar().Where(r => !r.Nombre.Contains("-antes-de-restaurar", StringComparison.Ordinal)).Skip(cantidad))
        {
            File.Delete(viejo.Ruta);
            File.Delete(viejo.Ruta + Marca);
        }
    }

    public Stream Abrir(string ruta) => File.OpenRead(ruta);

    public void MarcarSubido(string ruta) => File.WriteAllText(ruta + Marca, string.Empty);

    public async Task RestaurarAsync(string ruta, DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        if (!File.Exists(ruta))
        {
            throw new DominioException("El archivo de respaldo no existe.");
        }

        var terminalRespaldo = await LeerTerminalAsync(ruta, cancellationToken)
            ?? throw new DominioException("El archivo no es un respaldo de una caja ConPOS registrada.");
        await using (var db = await fabrica.CreateDbContextAsync(cancellationToken))
        {
            var actual = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => (Guid?)c.TerminalId).FirstOrDefaultAsync(cancellationToken);
            if (actual is { } terminal && terminal != terminalRespaldo)
            {
                throw new DominioException("El respaldo es de otra caja: solo se puede restaurar uno de esta misma caja.");
            }
        }

        // Por si acaso: copia de lo que hay ahora antes de reemplazarlo.
        if (File.Exists(RutaBase))
        {
            await CrearAsync(ahora, "antes-de-restaurar", cancellationToken);
        }

        await UnoALaVez.WaitAsync(cancellationToken);
        try
        {
            SqliteConnection.ClearAllPools();
            File.Copy(ruta, RutaBase, overwrite: true);
            File.Delete(RutaBase + "-wal");
            File.Delete(RutaBase + "-shm");

            await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
            await db.Database.MigrateAsync(cancellationToken);   // el respaldo puede ser de una versión anterior
            var configuracion = await db.Configuracion.SingleAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken);
            configuracion.RestauradaEn = ahora;
            await db.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            UnoALaVez.Release();
        }
    }

    public async Task<int> PurgarAsync(DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var hace30 = ahora.AddDays(-30);
        var hace90 = ahora.AddDays(-90);
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var operaciones = await db.OperacionesPendientes.Where(o => o.Enviada && !o.Rechazada && o.EnviadaEn < hace30).ExecuteDeleteAsync(cancellationToken);
        var movimientos = await db.MovimientosInventario.Where(m => m.Sincronizado && m.SincronizadoEn < hace30).ExecuteDeleteAsync(cancellationToken);
        var xml = await db.Comprobantes
            .Where(c => (c.Estado == EstadoFiscal.Aceptado || c.Estado == EstadoFiscal.AceptadoCondicional) && c.FechaFirma < hace90 && c.Xml != null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Xml, (string?)null).SetProperty(c => c.XmlResumen, (string?)null), cancellationToken);
        return operaciones + movimientos + xml;
    }

    private static async Task<Guid?> LeerTerminalAsync(string ruta, CancellationToken cancellationToken)
    {
        try
        {
            await using var conexion = new SqliteConnection($"Data Source={ruta};Mode=ReadOnly;Pooling=False");
            await conexion.OpenAsync(cancellationToken);
            await using var comando = conexion.CreateCommand();
            comando.CommandText = "SELECT TerminalId FROM configuracion LIMIT 1";
            return await comando.ExecuteScalarAsync(cancellationToken) is string texto && Guid.TryParse(texto, out var id) ? id : null;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    private static RespaldoLocalDto Leer(string ruta)
    {
        var info = new FileInfo(ruta);
        var fecha = TryFecha(info.Name) ?? new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
        return new RespaldoLocalDto(info.FullName, info.Name, fecha, info.Length, File.Exists(ruta + Marca));
    }

    /// <summary>La fecha va en el nombre (hora dominicana): caja-3-20261120-153000.db</summary>
    private static DateTimeOffset? TryFecha(string nombre)
    {
        var partes = Path.GetFileNameWithoutExtension(nombre).Split('-');
        return partes.Length >= 4 && DateTime.TryParseExact(partes[2] + partes[3], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? new DateTimeOffset(local, HoraDominicana.Desfase)
            : null;
    }
}
