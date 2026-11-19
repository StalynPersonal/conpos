using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class SistemaService(IInformacionSistema informacion, TimeProvider reloj) : ISistemaService
{
    public Task<EstadoSistemaDto> ObtenerEstadoAsync(CancellationToken cancellationToken)
    {
        var estado = new EstadoSistemaDto(
            informacion.Version,
            informacion.VersionMinimaCaja,
            reloj.GetUtcNow(),
            informacion.Ambiente);

        return Task.FromResult(estado);
    }
}
