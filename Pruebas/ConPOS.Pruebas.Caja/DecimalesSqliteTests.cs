using ConPOS.Caja.Infraestructura.Persistencia.Convertidores;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

/// <summary>Verifica la decisión de guardar decimal como INTEGER escalado en SQLite (ADR 0004).</summary>
public sealed class DecimalesSqliteTests : IAsyncLifetime
{
    private readonly SqliteConnection _conexion = new("Data Source=:memory:");
    private ContextoPrueba _db = null!;

    public async Task InitializeAsync()
    {
        await _conexion.OpenAsync();
        _db = new ContextoPrueba(new DbContextOptionsBuilder<ContextoPrueba>().UseSqlite(_conexion).Options);
        await _db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _conexion.DisposeAsync();
    }

    [Fact]
    public async Task La_suma_en_SQL_es_exacta()
    {
        // 0.1 + 0.2 en punto flotante da 0.30000000000000004; con enteros escalados es exacto.
        _db.Lineas.AddRange(new Linea { Monto = 0.1m }, new Linea { Monto = 0.2m }, new Linea { Monto = 1234567.8912m });
        await _db.SaveChangesAsync();

        var suma = await _db.Lineas.SumAsync(l => l.Monto);

        Assert.Equal(1234568.1912m, suma);
    }

    [Fact]
    public async Task Ordena_y_filtra_en_SQL_correctamente()
    {
        _db.Lineas.AddRange(new Linea { Monto = 10m }, new Linea { Monto = 9.5m }, new Linea { Monto = 100m });
        await _db.SaveChangesAsync();

        var ordenados = await _db.Lineas.OrderBy(l => l.Monto).Select(l => l.Monto).ToListAsync();
        var mayores = await _db.Lineas.CountAsync(l => l.Monto > 9.75m);

        Assert.Equal([9.5m, 10m, 100m], ordenados);
        Assert.Equal(2, mayores);
    }

    [Fact]
    public async Task Se_guarda_como_entero_con_cuatro_decimales()
    {
        _db.Lineas.Add(new Linea { Monto = 25.5m });
        await _db.SaveChangesAsync();

        await using var comando = _conexion.CreateCommand();
        comando.CommandText = "SELECT typeof(Monto) || ':' || Monto FROM Lineas";
        Assert.Equal("integer:255000", await comando.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Las_fechas_se_ordenan_y_filtran_en_SQL()
    {
        var baseUtc = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        _db.Lineas.AddRange(
            new Linea { Monto = 1, Fecha = baseUtc.AddMinutes(5) },
            new Linea { Monto = 2, Fecha = baseUtc },
            new Linea { Monto = 3, Fecha = baseUtc.AddHours(-4).ToOffset(TimeSpan.FromHours(-4)) }); // misma hora, otra zona
        await _db.SaveChangesAsync();

        var orden = await _db.Lineas.OrderBy(l => l.Fecha).ThenBy(l => l.Monto).Select(l => l.Monto).ToListAsync();
        var posteriores = await _db.Lineas.CountAsync(l => l.Fecha > baseUtc);
        var leida = await _db.Lineas.Where(l => l.Monto == 1).Select(l => l.Fecha).SingleAsync();

        Assert.Equal([3m, 2m, 1m], orden);
        Assert.Equal(1, posteriores);
        Assert.Equal(baseUtc.AddMinutes(5), leida);
    }

    private sealed class Linea
    {
        public int Id { get; set; }
        public decimal Monto { get; set; }
        public DateTimeOffset Fecha { get; set; }
    }

    private sealed class ContextoPrueba(DbContextOptions<ContextoPrueba> opciones) : DbContext(opciones)
    {
        public DbSet<Linea> Lineas => Set<Linea>();

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.GuardarDecimalesComoEnteros();
            configurationBuilder.GuardarFechasComoTicksUtc();
        }
    }
}
