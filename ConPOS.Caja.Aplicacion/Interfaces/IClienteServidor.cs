using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Comun.Contratos.Terminales;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Comunicación de la caja con el servidor central. La caja siempre inicia la conexión.</summary>
public interface IClienteServidor
{
    /// <summary>Devuelve el estado del servidor, o <c>null</c> si no está disponible.</summary>
    Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken);

    /// <summary>Registra la caja en el servidor indicado (antes de tener uno configurado).</summary>
    Task<ResultadoServidor<RegistrarTerminalResponse>> RegistrarAsync(
        Uri servidor, RegistrarTerminalRequest solicitud, CancellationToken cancellationToken);

    Task<ResultadoServidor<TokenTerminalResponse>> ObtenerTokenAsync(TokenTerminalRequest solicitud, CancellationToken cancellationToken);
}

/// <summary>Dirección del servidor: la guardada al registrar la caja, o la de appsettings.json.</summary>
public interface IUbicacionServidor
{
    Uri? Url { get; }
    void Establecer(Uri url);
}
