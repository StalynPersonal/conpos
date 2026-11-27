using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Aplicacion.Servicios;

public sealed class EstadoConexionService(
    IClienteServidor clienteServidor,
    IInformacionCaja informacionCaja,
    IParametrosLocales parametros,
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

        // La última medición queda guardada: si el reloj está desfasado, la caja no emite aunque luego pierda la conexión.
        var desfase = ahora - estado.HoraServidor;
        try
        {
            await parametros.RegistrarDesfaseAsync(desfase, ahora, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // Antes de crear la base local (primer arranque) no hay dónde guardarla.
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
