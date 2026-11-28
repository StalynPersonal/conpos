using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Licencias;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class LicenciaService(
    IProveedorLicencia proveedor,
    ITerminalRepository terminales,
    IEmpresaRepository empresas,
    TimeProvider reloj) : ILicenciaService
{
    public async Task<LicenciaDto> ObtenerAsync(CancellationToken cancellationToken) =>
        await CrearDtoAsync(proveedor.ObtenerActual(), cancellationToken);

    /// <summary>
    /// La licencia se emite para el RNC del cliente: si la empresa ya está configurada con otro RNC, se rechaza antes de
    /// guardarla (la licencia anterior sigue igual).
    /// </summary>
    public async Task<LicenciaDto> CargarAsync(string contenido, CancellationToken cancellationToken)
    {
        var verificada = proveedor.Verificar(contenido);
        if (await empresas.ObtenerAsync(cancellationToken) is { } empresa && !verificada.EsDelRnc(empresa.Rnc))
        {
            throw new DominioException(
                $"La licencia es del RNC {verificada.Rnc} ({verificada.Cliente}) y esta empresa tiene el RNC {empresa.Rnc}: no corresponde a este negocio.");
        }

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
        var empresa = await empresas.ObtenerAsync(cancellationToken);
        return new LicenciaDto(true, datos.Cliente, datos.Rnc, datos.Cajas, enUso, datos.VenceEn, datos.EstaVigente(hoy),
            empresa is null || datos.EsDelRnc(empresa.Rnc));
    }
}
