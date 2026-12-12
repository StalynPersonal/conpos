using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Respaldos;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.Logging;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class RespaldoService(
    IRespaldoRepository repositorio,
    IAlmacenRespaldos almacen,
    ITerminalRepository terminales,
    ISucursalRepository sucursales,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj,
    ILogger<RespaldoService> logger) : IRespaldoService
{
    /// <summary>Copias que se conservan de la base de cada caja.</summary>
    public const int RespaldosPorCaja = 7;

    public async Task<ResumenRespaldosDto> ObtenerAsync(CancellationToken cancellationToken)
    {
        var configuracion = await ConfiguracionAsync(cancellationToken);
        var carpeta = Carpeta(configuracion);
        var cajas = await EnriquecerCajasAsync(almacen.ListarCajas(carpeta), cancellationToken);
        return new ResumenRespaldosDto(Mapear(configuracion), carpeta, almacen.RutaPgDump, almacen.ListarServidor(carpeta), cajas);
    }

    /// <summary>Agrega a cada respaldo de caja su sucursal y su número dentro de la sucursal (el nombre de carpeta solo trae el número global).</summary>
    private async Task<IReadOnlyList<ArchivoRespaldoDto>> EnriquecerCajasAsync(IReadOnlyList<ArchivoRespaldoDto> cajas, CancellationToken cancellationToken)
    {
        if (cajas.Count == 0)
        {
            return cajas;
        }

        var listaTerminales = await terminales.ListarAsync(cancellationToken);
        var listaSucursales = await sucursales.ListarAsync(cancellationToken);
        var sucursalPorId = listaSucursales.ToDictionary(s => s.Id);
        var terminalPorNumero = listaTerminales.GroupBy(t => t.Numero).ToDictionary(g => g.Key, g => g.First());

        return cajas.Select(a =>
        {
            if (a.NumeroCaja is not { } numero || !terminalPorNumero.TryGetValue(numero, out var terminal))
            {
                return a;
            }

            var sucursal = sucursalPorId.TryGetValue(terminal.SucursalId, out var s) ? s.Nombre : null;
            return a with { NumeroEnSucursal = terminal.NumeroEnSucursal, Sucursal = sucursal };
        }).ToList();
    }

    public async Task GuardarConfiguracionAsync(GuardarConfiguracionRespaldoDto dto, CancellationToken cancellationToken)
    {
        var configuracion = await ConfiguracionAsync(cancellationToken);
        configuracion.Actualizar(dto.Activo, dto.Hora, dto.CarpetaPrincipal, dto.CarpetaSecundaria, dto.DiasRetencion);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<ArchivoRespaldoDto> RespaldarAhoraAsync(CancellationToken cancellationToken)
    {
        var configuracion = await ConfiguracionAsync(cancellationToken);
        var ahora = reloj.GetUtcNow();
        try
        {
            var archivo = await almacen.RespaldarBaseAsync(Carpeta(configuracion), ahora, cancellationToken);
            if (configuracion.CarpetaSecundaria is { } secundaria)
            {
                almacen.Copiar(archivo.Ruta, secundaria);
                almacen.Depurar(secundaria, configuracion.DiasRetencion, ahora);
            }

            var borrados = almacen.Depurar(Carpeta(configuracion), configuracion.DiasRetencion, ahora);
            configuracion.RegistrarExito(ahora, archivo.Archivo);
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
            logger.LogInformation("Respaldo {Archivo} ({Bytes} bytes); vencidos borrados: {Borrados}", archivo.Archivo, archivo.Bytes, borrados);
            return archivo;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogError(ex, "Falló el respaldo de la base");
            configuracion.RegistrarFallo(ahora, ex.Message);
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
            throw new DominioException($"No se pudo hacer el respaldo: {ex.Message}");
        }
    }

    public async Task RestaurarServidorAsync(string archivo, CancellationToken cancellationToken)
    {
        var configuracion = await ConfiguracionAsync(cancellationToken);
        var carpeta = Carpeta(configuracion);
        // Solo se restaura un respaldo del propio servidor que esté en la lista (nada de rutas arbitrarias).
        var elegido = almacen.ListarServidor(carpeta).FirstOrDefault(a => string.Equals(a.Archivo, archivo, StringComparison.OrdinalIgnoreCase))
            ?? throw new DominioException("El respaldo indicado no existe.");

        try
        {
            await almacen.RestaurarBaseAsync(elegido.Ruta, cancellationToken);
            logger.LogWarning("Base del servidor restaurada desde {Archivo}", elegido.Archivo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogError(ex, "Falló la restauración de la base desde {Archivo}", elegido.Archivo);
            throw new DominioException($"No se pudo restaurar el respaldo: {ex.Message}");
        }
    }

    public async Task<ArchivoRespaldoDto?> EjecutarSiCorrespondeAsync(CancellationToken cancellationToken)
    {
        var configuracion = await ConfiguracionAsync(cancellationToken);
        if (!configuracion.Corresponde(reloj.GetUtcNow()))
        {
            return null;
        }

        try
        {
            return await RespaldarAhoraAsync(cancellationToken);
        }
        catch (DominioException)
        {
            return null; // ya quedó registrado el fallo; se reintenta en una hora
        }
    }

    public async Task<ArchivoRespaldoDto> RecibirRespaldoCajaAsync(Guid terminalId, string nombre, Stream contenido, CancellationToken cancellationToken)
    {
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken) ?? throw new DominioException("La caja no existe.");
        var configuracion = await ConfiguracionAsync(cancellationToken);
        return await almacen.GuardarCajaAsync(Carpeta(configuracion), terminal.Numero, reloj.GetUtcNow(), contenido, RespaldosPorCaja, cancellationToken);
    }

    public async Task<string?> ObtenerRutaAsync(string archivo, CancellationToken cancellationToken)
    {
        var resumen = await ObtenerAsync(cancellationToken);
        return resumen.Servidor.Concat(resumen.Cajas).FirstOrDefault(a => string.Equals(a.Archivo, archivo, StringComparison.OrdinalIgnoreCase))?.Ruta;
    }

    private string Carpeta(ConfiguracionRespaldo c) => c.CarpetaPrincipal ?? almacen.CarpetaPredeterminada;

    private async Task<ConfiguracionRespaldo> ConfiguracionAsync(CancellationToken cancellationToken)
    {
        if (await repositorio.ObtenerAsync(cancellationToken) is { } existente)
        {
            return existente;
        }

        var nueva = new ConfiguracionRespaldo();
        repositorio.Agregar(nueva);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return nueva;
    }

    private static ConfiguracionRespaldoDto Mapear(ConfiguracionRespaldo c) => new(
        c.Activo, c.Hora, c.CarpetaPrincipal, c.CarpetaSecundaria, c.DiasRetencion, c.UltimoIntento, c.UltimoExitoso, c.UltimoArchivo, c.UltimoError);
}
