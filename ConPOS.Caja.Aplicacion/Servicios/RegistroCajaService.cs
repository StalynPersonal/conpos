using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Contratos.Terminales;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>Primer arranque de la caja: se registra en el servidor y descarga lo necesario para trabajar sin conexión.</summary>
public sealed class RegistroCajaService(
    IClienteServidor clienteServidor,
    IAlmacenLocal almacenLocal,
    IUbicacionServidor ubicacionServidor,
    IInformacionCaja informacionCaja) : IRegistroCajaService
{
    public async Task<bool> EstaRegistradaAsync(CancellationToken cancellationToken) =>
        await almacenLocal.ObtenerConfiguracionAsync(cancellationToken) is not null;

    public async Task<ResultadoOperacion> RegistrarAsync(string urlServidor, string codigoRegistro, CancellationToken cancellationToken)
    {
        if (await EstaRegistradaAsync(cancellationToken))
        {
            return ResultadoOperacion.Falla("Esta caja ya está registrada.");
        }

        if (!Uri.TryCreate(urlServidor?.Trim(), UriKind.Absolute, out var servidor) || servidor.Scheme is not ("http" or "https"))
        {
            return ResultadoOperacion.Falla("Escriba la dirección del servidor, por ejemplo http://192.168.1.10:5080");
        }

        if (string.IsNullOrWhiteSpace(codigoRegistro))
        {
            return ResultadoOperacion.Falla("Escriba el código de registro que generó el administrador.");
        }

        var terminalId = Guid.CreateVersion7();
        var resultado = await clienteServidor.RegistrarAsync(
            servidor,
            new RegistrarTerminalRequest(terminalId, codigoRegistro.Trim(), Environment.MachineName, informacionCaja.VersionLocal),
            cancellationToken);

        if (resultado.Valor is not { } respuesta)
        {
            return ResultadoOperacion.Falla(resultado.Error ?? "No se pudo registrar la caja.");
        }

        await almacenLocal.GuardarRegistroAsync(terminalId, servidor, respuesta, cancellationToken);
        ubicacionServidor.Establecer(servidor);
        await almacenLocal.RegistrarAuditoriaAsync(
            "RegistroCaja", "Terminal", terminalId, $"Registrada como caja {respuesta.Configuracion.NumeroCaja} en {servidor}", null, cancellationToken);

        return ResultadoOperacion.Ok();
    }
}
