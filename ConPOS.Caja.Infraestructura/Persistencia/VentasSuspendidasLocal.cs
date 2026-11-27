using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class VentasSuspendidasLocal(IDbContextFactory<CajaDbContext> fabrica) : IVentasSuspendidasLocal
{
    public async Task GuardarAsync(VentaSuspendidaLocal venta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        db.VentasSuspendidas.Add(new VentaSuspendidaModelo
        {
            Id = venta.Id,
            Fecha = venta.Fecha,
            Usuario = venta.Usuario,
            Cliente = venta.Cliente,
            Total = venta.Total,
            Articulos = venta.Articulos,
            Nota = venta.Nota,
            Datos = venta.Datos,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VentaSuspendidaLocal>> ListarAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return (await db.VentasSuspendidas.AsNoTracking().ToListAsync(cancellationToken))
            .OrderBy(v => v.Fecha)
            .Select(Mapear)
            .ToList();
    }

    public async Task<VentaSuspendidaLocal?> ObtenerAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.VentasSuspendidas.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, cancellationToken) is { } v ? Mapear(v) : null;
    }

    public async Task EliminarAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        await db.VentasSuspendidas.Where(v => v.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    private static VentaSuspendidaLocal Mapear(VentaSuspendidaModelo v) =>
        new(v.Id, v.Fecha, v.Usuario, v.Cliente, v.Total, v.Articulos, v.Nota, v.Datos);
}
