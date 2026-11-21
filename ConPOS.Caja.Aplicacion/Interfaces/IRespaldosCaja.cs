using ConPOS.Caja.Aplicacion.Dtos;

namespace ConPOS.Caja.Aplicacion.Interfaces;

public sealed record RespaldoLocalDto(string Ruta, string Nombre, DateTimeOffset Fecha, long Bytes, bool Subido);

/// <summary>
/// Respaldos de la base local (flujo 3.23): copia en caliente al cerrar el turno y una vez al día, subida al servidor y
/// restauración. Después de restaurar, la caja no emite comprobantes hasta sincronizar (así no repite ningún e-NCF).
/// </summary>
public interface IRespaldosCaja
{
    IReadOnlyList<RespaldoLocalDto> Listar();

    Task<RespaldoLocalDto> RespaldarAhoraAsync(CancellationToken cancellationToken);

    /// <summary>Respalda si el último tiene más de un día (o no hay ninguno).</summary>
    Task<RespaldoLocalDto?> RespaldarSiCorrespondeAsync(CancellationToken cancellationToken);

    /// <summary>Reemplaza la base local por el respaldo (antes guarda una copia de la actual). Hay que reiniciar ConPOS.</summary>
    Task<Resultado<string>> RestaurarAsync(string ruta, CancellationToken cancellationToken);
}

/// <summary>Archivos de respaldo de la base SQLite (lo implementa Infraestructura).</summary>
public interface IRespaldoLocal
{
    /// <summary>C:\ProgramData\ConPOS\Caja\respaldos</summary>
    string Carpeta { get; }

    /// <summary>Copia en caliente con la API de respaldo de SQLite (consistente aunque la caja esté vendiendo).</summary>
    Task<RespaldoLocalDto> CrearAsync(DateTimeOffset fecha, string? sufijo, CancellationToken cancellationToken);

    IReadOnlyList<RespaldoLocalDto> Listar();

    void Conservar(int cantidad);

    Stream Abrir(string ruta);

    void MarcarSubido(string ruta);

    /// <summary>Valida que el respaldo sea de esta caja, reemplaza la base, aplica migraciones y la marca como restaurada.</summary>
    Task RestaurarAsync(string ruta, DateTimeOffset ahora, CancellationToken cancellationToken);

    /// <summary>
    /// Borra lo ya sincronizado que la caja no necesita: operaciones enviadas y movimientos de inventario confirmados
    /// (más de 30 días) y el XML de los e-CF aceptados por la DGII (más de 90 días; el servidor los conserva).
    /// </summary>
    Task<int> PurgarAsync(DateTimeOffset ahora, CancellationToken cancellationToken);
}

/// <summary>
/// Actualizaciones automáticas (flujo 3.24): cuando la caja ve al servidor revisa si hay versión nueva (como mucho una vez
/// por hora), la descarga en segundo plano y queda lista para instalarse al cerrar ConPOS. Nunca interrumpe una venta.
/// </summary>
public interface IActualizacionesCaja
{
    /// <summary>Versión descargada y lista para instalarse al cerrar; null si no hay.</summary>
    string? VersionLista { get; }

    Task RevisarAsync(CancellationToken cancellationToken);

    /// <summary>Cierra ConPOS, instala la versión lista y vuelve a abrir (se ofrece al cerrar el turno).</summary>
    bool ReiniciarParaActualizar();
}
