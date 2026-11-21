using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Excepciones;
using Microsoft.Extensions.Logging;

namespace ConPOS.Caja.Aplicacion.Servicios;

public sealed class RespaldosCajaService(
    IRespaldoLocal respaldo,
    IRegistroCajaService registro,
    IVentaEnCurso ventaEnCurso,
    TimeProvider reloj,
    ILogger<RespaldosCajaService> logger) : IRespaldosCaja
{
    /// <summary>Copias que se conservan en la caja.</summary>
    public const int Conservar = 14;

    public static readonly TimeSpan Frecuencia = TimeSpan.FromDays(1);

    public IReadOnlyList<RespaldoLocalDto> Listar() => respaldo.Listar();

    public async Task<RespaldoLocalDto> RespaldarAhoraAsync(CancellationToken cancellationToken)
    {
        var creado = await respaldo.CrearAsync(reloj.GetUtcNow(), null, cancellationToken);
        respaldo.Conservar(Conservar);
        var purgados = await respaldo.PurgarAsync(reloj.GetUtcNow(), cancellationToken);
        logger.LogInformation("Respaldo local {Nombre} ({Bytes} bytes); purgados {Purgados} registros ya sincronizados", creado.Nombre, creado.Bytes, purgados);
        return creado;
    }

    public async Task<RespaldoLocalDto?> RespaldarSiCorrespondeAsync(CancellationToken cancellationToken)
    {
        if (!await registro.EstaRegistradaAsync(cancellationToken))
        {
            return null;
        }

        var ultimo = respaldo.Listar().FirstOrDefault();
        return ultimo is null || reloj.GetUtcNow() - ultimo.Fecha >= Frecuencia ? await RespaldarAhoraAsync(cancellationToken) : null;
    }

    public async Task<Resultado<string>> RestaurarAsync(string ruta, CancellationToken cancellationToken)
    {
        if (!ventaEnCurso.EstaVacia)
        {
            return Resultado<string>.Falla("Termine o anule la venta en curso antes de restaurar.");
        }

        try
        {
            await respaldo.RestaurarAsync(ruta, reloj.GetUtcNow(), cancellationToken);
            logger.LogWarning("Base local restaurada desde {Ruta}", ruta);
            return Resultado<string>.Ok(
                "Base restaurada. Cierre y vuelva a abrir ConPOS. Hasta sincronizar con el servidor no se emiten comprobantes (así no se repite ningún e-NCF).");
        }
        catch (Exception ex) when (ex is DominioException or IOException or UnauthorizedAccessException)
        {
            return Resultado<string>.Falla(ex.Message);
        }
    }
}

public sealed class ActualizacionesCaja(IActualizadorAplicacion actualizador, TimeProvider reloj, ILogger<ActualizacionesCaja> logger) : IActualizacionesCaja
{
    public static readonly TimeSpan Frecuencia = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _unaALaVez = new(1, 1);
    private DateTimeOffset? _ultimaRevision;

    public string? VersionLista { get; private set; }

    public async Task RevisarAsync(CancellationToken cancellationToken)
    {
        if (!actualizador.EstaInstalada || VersionLista is not null || (_ultimaRevision is { } ultima && reloj.GetUtcNow() - ultima < Frecuencia))
        {
            return;
        }

        if (!await _unaALaVez.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            _ultimaRevision = reloj.GetUtcNow();
            VersionLista = await actualizador.PrepararAsync(cancellationToken);
            if (VersionLista is not null)
            {
                logger.LogInformation("Versión {Version} descargada: se instala al cerrar ConPOS", VersionLista);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudo revisar o descargar la actualización");
        }
        finally
        {
            _unaALaVez.Release();
        }
    }

    public bool ReiniciarParaActualizar()
    {
        if (VersionLista is null)
        {
            return false;
        }

        actualizador.ReiniciarParaActualizar();
        return true;
    }
}
