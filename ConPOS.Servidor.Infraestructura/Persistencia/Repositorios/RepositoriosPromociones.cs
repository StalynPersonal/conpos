using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class PromocionRepository(ConPOSDbContext db) : IPromocionRepository
{
    public async Task<IReadOnlyList<Promocion>> ListarAsync(bool incluirInactivas, CancellationToken cancellationToken) =>
        await db.Promociones.Where(p => !p.Eliminado && (incluirInactivas || p.Activa)).OrderBy(p => p.Nombre).ToListAsync(cancellationToken);

    public Task<Promocion?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Promociones.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Agregar(Promocion promocion) => db.Promociones.Add(promocion);
}
