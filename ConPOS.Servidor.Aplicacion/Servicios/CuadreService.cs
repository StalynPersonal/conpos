using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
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

        // El efectivo usa la tolerancia de la empresa; las demás formas de pago deben cuadrar exactas. El cuadre es por forma.
        var tolerancia = (await empresas.ObtenerAsync(cancellationToken))?.ToleranciaCierre ?? 0m;
        var tolerancias = new Dictionary<MetodoPago, decimal> { [MetodoPago.Efectivo] = tolerancia };

        turno.Cuadrar(
            conteos.Select(c => (c.FormaPagoId, c.Contado)).ToList(),
            tolerancias,
            motivo,
            usuario,
            reloj.GetUtcNow());

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<ArchivoDto?> ComprobanteCuadreAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        var d = await consulta.ObtenerAsync(turnoId, cancellationToken);
        if (d is null || d.Estado != EstadoTurno.Cuadrado)
        {
            return null;
        }

        var empresa = await empresas.ObtenerAsync(cancellationToken);
        var metodos = d.Metodos
            .Select(m => new LineaCuadreMetodo(m.NombreForma, m.Esperado, m.Declarado, m.Contado ?? 0, m.Diferencia ?? 0))
            .ToList();
        var denominaciones = d.Denominaciones
            .Select(x => new LineaCuadreDenominacion(x.Valor, x.Cantidad))
            .ToList();

        var datos = new DatosCuadreCaja(
            empresa?.Nombre ?? "ConPOS",
            empresa?.Rnc,
            empresa?.Direccion,
            empresa?.Telefono,
            d.NumeroTurno,
            d.NumeroCaja,
            d.Sucursal,
            d.Cajero,
            d.Apertura,
            d.Cierre,
            d.CuadradoPor,
            d.CuadradoEn,
            d.MotivoDiferencia,
            metodos,
            denominaciones);

        var nombre = $"cuadre-turno-{d.NumeroTurno}-caja-{d.NumeroCaja}.pdf";
        return new ArchivoDto(nombre, CuadreCajaPdf.TipoContenido, CuadreCajaPdf.Generar(datos));
    }

    private static DateTimeOffset AInicioUtc(DateOnly fecha) =>
        new DateTimeOffset(fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-4)).ToUniversalTime();
}
