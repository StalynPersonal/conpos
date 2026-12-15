using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

public interface IInventarioService
{
    Task<IReadOnlyList<AlmacenDto>> ListarAlmacenesAsync(CancellationToken cancellationToken);
    Task<AlmacenDto> CrearAlmacenAsync(Guid sucursalId, string nombre, CancellationToken cancellationToken);

    /// <summary>Renombra un almacén (no cambia su sucursal ni su tipo).</summary>
    Task<AlmacenDto> ActualizarAlmacenAsync(Guid id, string nombre, CancellationToken cancellationToken);
    Task<PaginaDto<ExistenciaDto>> BuscarExistenciasAsync(FiltroExistenciasDto filtro, CancellationToken cancellationToken);
    Task<IReadOnlyList<MovimientoDto>> KardexAsync(Guid productoId, Guid? almacenId, CancellationToken cancellationToken);

    /// <summary>Punto único de entrada de movimientos. Idempotente por Id.</summary>
    Task<ResultadoMovimientoDto> RegistrarMovimientoAsync(RegistrarMovimientoDto dto, CancellationToken cancellationToken);

    Task<ResultadoMovimientoDto> AjustarAsync(AjusteInventarioDto dto, CancellationToken cancellationToken);
    Task<AlertasInventarioDto> ObtenerAlertasAsync(CancellationToken cancellationToken);
}

public interface IConteoService
{
    Task<IReadOnlyList<ConteoDto>> ListarAsync(CancellationToken cancellationToken);
    Task<ConteoDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<Guid> CrearAsync(CrearConteoDto dto, CancellationToken cancellationToken);
    Task ContarAsync(Guid id, IReadOnlyDictionary<Guid, decimal?> cantidades, CancellationToken cancellationToken);
    Task AplicarAsync(Guid id, string motivo, CancellationToken cancellationToken);
    Task CancelarAsync(Guid id, CancellationToken cancellationToken);
}

public interface ITransferenciaService
{
    Task<IReadOnlyList<TransferenciaDto>> ListarAsync(CancellationToken cancellationToken);
    Task<TransferenciaDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Crea y envía: la mercancía sale del origen y queda "en tránsito".</summary>
    Task<Guid> CrearAsync(CrearTransferenciaDto dto, CancellationToken cancellationToken);

    /// <summary>Entra al destino lo recibido; lo que falte queda como diferencia.</summary>
    Task RecibirAsync(Guid id, IReadOnlyDictionary<Guid, decimal> cantidadesRecibidas, CancellationToken cancellationToken);

    /// <summary>Anula una transferencia en tránsito: la mercancía vuelve al origen.</summary>
    Task CancelarAsync(Guid id, CancellationToken cancellationToken);
}
