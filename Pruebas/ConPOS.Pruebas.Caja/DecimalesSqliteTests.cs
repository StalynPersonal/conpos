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

    private sealed class Linea
    {
        public int Id { get; set; }
        public decimal Monto { get; set; }
    }

    private sealed class ContextoPrueba(DbContextOptions<ContextoPrueba> opciones) : DbContext(opciones)
    {
        public DbSet<Linea> Lineas => Set<Linea>();

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            configurationBuilder.GuardarDecimalesComoEnteros();
    }
}
