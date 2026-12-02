using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class CuadreService(
    ICuadresConsulta consulta,
    ITurnoRepository turnos,
    IEmpresaRepository empresas,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : ICuadreService
{
    public Task<IReadOnlyList<CuadreResumenDto>> ListarAsync(EstadoTurno? estado, Guid? sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancellationToken) =>
        consulta.ListarAsync(estado, sucursalId, AInicioUtc(desde), AInicioUtc(hasta.AddDays(1)), cancellationToken);

    public Task<CuadreDetalleDto?> ObtenerAsync(Guid turnoId, CancellationToken cancellationToken) =>
        consulta.ObtenerAsync(turnoId, cancellationToken);

    public async Task CuadrarAsync(Guid turnoId, IReadOnlyCollection<ConteoCuadreDto> conteos, string? motivo, string usuario, CancellationToken cancellationToken)
    {
        var turno = await turnos.ObtenerConCuadreAsync(turnoId, cancellationToken)
            ?? throw new DominioException("El turno no existe.");

        // El efectivo usa la tolerancia de la empresa; las demás formas de pago deben cuadrar exactas.
        var tolerancia = (await empresas.ObtenerAsync(cancellationToken))?.ToleranciaCierre ?? 0m;
        var tolerancias = new Dictionary<MetodoPago, decimal> { [MetodoPago.Efectivo] = tolerancia };

        turno.Cuadrar(
            conteos.Select(c => (c.Metodo, c.Contado)).ToList(),
            tolerancias,
            motivo,
            usuario,
            reloj.GetUtcNow());

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    private static DateTimeOffset AInicioUtc(DateOnly fecha) =>
        new DateTimeOffset(fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-4)).ToUniversalTime();
}
