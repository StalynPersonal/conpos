using ConPOS.Comun.Dominio.Respaldos;

namespace ConPOS.Comun.Dominio.Repositorios;

/// <summary>Configuración de respaldos del servidor (una sola fila).</summary>
public interface IRespaldoRepository
{
    Task<ConfiguracionRespaldo?> ObtenerAsync(CancellationToken cancellationToken);
    void Agregar(ConfiguracionRespaldo configuracion);
}
