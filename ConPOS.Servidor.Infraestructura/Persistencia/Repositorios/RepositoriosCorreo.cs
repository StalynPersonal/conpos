using ConPOS.Comun.Dominio.Correo;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class ConfiguracionCorreoRepository(ConPOSDbContext db) : IConfiguracionCorreoRepository
{
    public Task<ConfiguracionCorreo?> ObtenerAsync(CancellationToken cancellationToken) =>
        db.ConfiguracionesCorreo.OrderBy(c => c.CreadoEn).FirstOrDefaultAsync(cancellationToken);

    public void Agregar(ConfiguracionCorreo configuracion) => db.ConfiguracionesCorreo.Add(configuracion);
}
