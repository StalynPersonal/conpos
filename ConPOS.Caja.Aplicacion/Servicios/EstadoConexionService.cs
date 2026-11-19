using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Aplicacion.Servicios;

public sealed class EstadoConexionService(
    IClienteServidor clienteServidor,
    IInformacionCaja informacionCaja,
    TimeProvider reloj) : IEstadoConexionService
{
    public async Task<EstadoConexionDto> VerificarAsync(CancellationToken cancellationToken)
    {
        var estado = await clienteServidor.ObtenerEstadoAsync(cancellationToken);
        var ahora = reloj.GetUtcNow();
        var versionLocal = informacionCaja.VersionLocal;

        if (estado is null)
        {
            return new EstadoConexionDto(false, versionLocal, null, false, null, ahora);
        }

        return new EstadoConexionDto(
            ServidorDisponible: true,
            VersionLocal: versionLocal,
            VersionServidor: estado.Version,
            RequiereActualizacion: EsMenor(versionLocal, estado.VersionMinimaCaja),
            DesfaseReloj: ahora - estado.HoraServidor,
            VerificadoEn: ahora);
    }

    private static bool EsMenor(string version, string minima) =>
        Version.TryParse(version, out var actual)
        && Version.TryParse(minima, out var requerida)
        && actual < requerida;
}
