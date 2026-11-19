using ConPOS.Comun.Contratos.Sistema;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Comunicación de la caja con el servidor central. La caja siempre inicia la conexión.</summary>
public interface IClienteServidor
{
    /// <summary>Devuelve el estado del servidor, o <c>null</c> si no está disponible.</summary>
    Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken);
}
