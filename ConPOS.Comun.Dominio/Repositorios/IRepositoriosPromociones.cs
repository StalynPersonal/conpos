using ConPOS.Comun.Dominio.Promociones;

namespace ConPOS.Comun.Dominio.Repositorios;

public interface IPromocionRepository
{
    Task<IReadOnlyList<Promocion>> ListarAsync(bool incluirInactivas, CancellationToken cancellationToken);
    Task<Promocion?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(Promocion promocion);
}
