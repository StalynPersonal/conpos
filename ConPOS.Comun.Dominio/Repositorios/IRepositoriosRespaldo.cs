using ConPOS.Comun.Dominio.Respaldos;

namespace ConPOS.Comun.Dominio.Repositorios;

/// <summary>Configuración del correo saliente (una sola fila).</summary>
public interface IConfiguracionCorreoRepository
{
    Task<Correo.ConfiguracionCorreo?> ObtenerAsync(CancellationToken cancellationToken);
    void Agregar(Correo.ConfiguracionCorreo configuracion);
}

/// <summary>Configuración de respaldos del servidor (una sola fila).</summary>
public interface IRespaldoRepository
{
    Task<ConfiguracionRespaldo?> ObtenerAsync(CancellationToken cancellationToken);
    void Agregar(ConfiguracionRespaldo configuracion);
}
