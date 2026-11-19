using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

public interface ISistemaService
{
    Task<EstadoSistemaDto> ObtenerEstadoAsync(CancellationToken cancellationToken);
}
