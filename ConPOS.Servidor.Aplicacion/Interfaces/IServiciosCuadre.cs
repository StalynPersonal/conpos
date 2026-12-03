using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Cuadre de los cierres de caja en el servidor (una persona autorizada cuenta el efectivo y lo demás).</summary>
public interface ICuadreService
{
    Task<IReadOnlyList<CuadreResumenDto>> ListarAsync(EstadoTurno? estado, Guid? sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancellationToken);

    Task<CuadreDetalleDto?> ObtenerAsync(Guid turnoId, CancellationToken cancellationToken);

    /// <summary>Concilia el turno con lo contado por forma de pago. Exige motivo si alguna diferencia supera su tolerancia.</summary>
    Task CuadrarAsync(Guid turnoId, IReadOnlyCollection<ConteoCuadreDto> conteos, string? motivo, string usuario, CancellationToken cancellationToken);

    /// <summary>Representación impresa (carta, PDF) de un turno ya cuadrado, para firmar y archivar. Devuelve null si el turno no existe o aún no está cuadrado.</summary>
    Task<ArchivoDto?> ComprobanteCuadreAsync(Guid turnoId, CancellationToken cancellationToken);
}

/// <summary>Consultas de solo lectura para la pantalla de cuadres.</summary>
public interface ICuadresConsulta
{
    Task<IReadOnlyList<CuadreResumenDto>> ListarAsync(EstadoTurno? estado, Guid? sucursalId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);

    Task<CuadreDetalleDto?> ObtenerAsync(Guid turnoId, CancellationToken cancellationToken);
}
