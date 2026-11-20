using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ConPOS.Caja.Infraestructura.Persistencia.Contextos;

/// <summary>Solo para `dotnet ef migrations` (la caja real arma el contexto en DependencyInjection).</summary>
internal sealed class FabricaDisenoCajaDbContext : IDesignTimeDbContextFactory<CajaDbContext>
{
    public CajaDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<CajaDbContext>().UseSqlite("Data Source=diseno-caja.db").Options);
}
