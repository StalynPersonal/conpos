using ConPOS.Caja.Aplicacion.Dtos;

namespace ConPOS.Caja.Aplicacion.Interfaces;

public interface IEstadoConexionService
{
    Task<EstadoConexionDto> VerificarAsync(CancellationToken cancellationToken);
}
