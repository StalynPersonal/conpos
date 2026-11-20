using ConPOS.Comun.Dominio.Licencias;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class LicenciaService(
    IProveedorLicencia proveedor,
    ITerminalRepository terminales,
    TimeProvider reloj) : ILicenciaService
{
    public async Task<LicenciaDto> ObtenerAsync(CancellationToken cancellationToken) =>
        await CrearDtoAsync(proveedor.ObtenerActual(), cancellationToken);

    public async Task<LicenciaDto> CargarAsync(string contenido, CancellationToken cancellationToken)
    {
        var datos = await proveedor.GuardarAsync(contenido, cancellationToken);
        return await CrearDtoAsync(datos, cancellationToken);
    }

    private async Task<LicenciaDto> CrearDtoAsync(DatosLicencia? datos, CancellationToken cancellationToken)
    {
        var enUso = await terminales.ContarActivasAsync(cancellationToken);
        if (datos is null)
        {
            return new LicenciaDto(false, null, null, 0, enUso, null, false);
        }

        var hoy = DateOnly.FromDateTime(reloj.GetUtcNow().UtcDateTime);
        return new LicenciaDto(true, datos.Cliente, datos.Rnc, datos.Cajas, enUso, datos.VenceEn, datos.EstaVigente(hoy));
    }
}
