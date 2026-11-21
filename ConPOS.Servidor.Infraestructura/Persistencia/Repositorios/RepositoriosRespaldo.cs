using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Respaldos;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class RespaldoRepository(ConPOSDbContext db) : IRespaldoRepository
{
    public Task<ConfiguracionRespaldo?> ObtenerAsync(CancellationToken cancellationToken) =>
        db.ConfiguracionesRespaldo.OrderBy(c => c.CreadoEn).FirstOrDefaultAsync(cancellationToken);

    public void Agregar(ConfiguracionRespaldo configuracion) => db.ConfiguracionesRespaldo.Add(configuracion);
}
