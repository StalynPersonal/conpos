using ConPOS.Comun.Contratos.Sincronizacion;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Resultado de una sincronización, para mostrar en la caja.</summary>
/// <param name="SecuenciasRecibidas">Bloques de e-NCF nuevos que recibió la caja.</param>
/// <param name="Avisos">Lo que no impide sincronizar pero hay que atender (ej. el servidor no tiene más e-NCF).</param>
public sealed record ResultadoSincronizacionDto(
    bool Exitosa,
    string Mensaje,
    int Enviadas,
    int Rechazadas,
    int Recibidos,
    int Pendientes,
    DateTimeOffset Fecha,
    int SecuenciasRecibidas = 0,
    IReadOnlyList<string>? Avisos = null,
    int ComprobantesEnviados = 0);

public sealed record OperacionRechazadaDto(Guid Id, long Secuencia, string Tipo, DateTimeOffset Fecha, string? Error);

/// <summary>Lado SQLite de la sincronización: outbox, cursores y aplicación de los cambios recibidos.</summary>
public interface IAlmacenSincronizacion
{
    /// <summary>Operaciones pendientes (ni enviadas ni rechazadas) en orden de consecutivo, con sus datos.</summary>
    Task<IReadOnlyList<OperacionSyncRequest>> ObtenerPendientesAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>
    /// Las rechazadas, con sus datos, para volver a preguntar por ellas: si en el servidor se reprocesaron (las apartadas
    /// por un error técnico), responde "ya recibida" y dejan de estar rechazadas.
    /// </summary>
    Task<IReadOnlyList<OperacionSyncRequest>> ObtenerRechazadasAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>Marca lo que confirmó el servidor. Solo lo confirmado deja de estar pendiente.</summary>
    Task MarcarResultadosAsync(IReadOnlyList<ResultadoOperacionSync> resultados, CancellationToken cancellationToken);

    Task<long> ObtenerCursorAsync(string entidad, CancellationToken cancellationToken);

    /// <summary>Aplica los cambios en una transacción y adelanta el cursor de la entidad a la mayor versión recibida.</summary>
    Task<int> AplicarAsync<T>(string entidad, IReadOnlyList<T> elementos, CancellationToken cancellationToken);

    Task<int> ContarPendientesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<OperacionRechazadaDto>> ListarRechazadasAsync(CancellationToken cancellationToken);
}

/// <summary>Token del servidor en memoria (vale unas horas): se renueva al vencer o si el servidor lo rechaza.</summary>
public interface ICacheTokenServidor
{
    string? Token { get; }
    void Guardar(string token, DateTimeOffset expiraEn);
    void Invalidar();
}

/// <summary>Una sincronización completa: subir, bajar y latido (flujo 3.13).</summary>
public interface ISincronizacionService
{
    Task<ResultadoSincronizacionDto> SincronizarAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Ejecuta la sincronización de a una por vez, en segundo plano cada cierto tiempo (con espera
/// progresiva si falla) o cuando el cajero la pide. Nunca bloquea la venta.
/// </summary>
public interface IMotorSincronizacion
{
    ResultadoSincronizacionDto? Ultimo { get; }
    bool EnCurso { get; }
    event Action? Cambio;

    Task<ResultadoSincronizacionDto> SincronizarAhoraAsync(CancellationToken cancellationToken);

    Task EjecutarPeriodicamenteAsync(TimeSpan intervalo, CancellationToken cancellationToken);
}
