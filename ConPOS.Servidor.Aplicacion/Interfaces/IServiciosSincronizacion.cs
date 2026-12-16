using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Sincronización con las cajas (flujo 3.13). Siempre la inicia la caja.</summary>
public interface ISincronizacionService
{
    /// <summary>Procesa en orden las operaciones de la caja; cada una en su transacción y una sola vez.</summary>
    Task<IReadOnlyList<ResultadoOperacionDto>> RecibirOperacionesAsync(
        Guid terminalId, IReadOnlyList<OperacionEntranteDto> operaciones, CancellationToken cancellationToken);

    /// <summary>Cambios de una entidad maestra con versión mayor que el cursor de la caja.</summary>
    Task<IReadOnlyList<T>> ObtenerCambiosAsync<T>(Guid terminalId, long desde, int limite, CancellationToken cancellationToken)
        where T : EntidadSincronizable;

    /// <summary>Existencias del almacén de la caja con versión mayor que el cursor.</summary>
    Task<IReadOnlyList<Existencia>> ObtenerCambiosExistenciasAsync(Guid terminalId, long desde, int limite, CancellationToken cancellationToken);

    Task RegistrarLatidoAsync(Guid terminalId, LatidoDto latido, CancellationToken cancellationToken);

    /// <summary>Operaciones rechazadas de todas las cajas (panel > Cajas y sincronización).</summary>
    Task<IReadOnlyList<OperacionRechazadaDto>> ListarRechazadasAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>Vuelve a procesar una operación apartada por un error técnico, con los datos que mandó la caja.</summary>
    Task<OperacionRechazadaDto> ReprocesarAsync(Guid operacionId, CancellationToken cancellationToken);
}

/// <summary>Notas de débito (E33) emitidas por el servidor desde el panel.</summary>
public interface INotaDebitoService
{
    Task<IReadOnlyList<NotaDebitoDto>> ListarAsync(int maximo, CancellationToken cancellationToken);
    Task<NotaDebitoDto> EmitirAsync(EmitirNotaDebitoDto dto, CancellationToken cancellationToken);
}

/// <summary>Ventas recibidas de las cajas (consolidadas en el servidor).</summary>
public interface IVentaService
{
    Task<ResumenVentasDto> ResumirDiaAsync(DateOnly dia, CancellationToken cancellationToken);

    /// <summary>Igual, solo con las cajas de la sucursal (null = todas).</summary>
    Task<ResumenVentasDto> ResumirDiaAsync(DateOnly dia, Guid? sucursalId, CancellationToken cancellationToken);

    /// <summary>Total por día de los últimos <paramref name="dias"/> días hasta <paramref name="hasta"/> (incluido).</summary>
    Task<IReadOnlyList<VentasDiaDto>> VentasPorDiaAsync(DateOnly hasta, int dias, Guid? sucursalId, CancellationToken cancellationToken);
    Task<IReadOnlyList<VentaRecibidaDto>> ListarRecientesAsync(int maximo, CancellationToken cancellationToken);
    Task<IReadOnlyList<CotizacionResumenDto>> ListarCotizacionesAsync(int maximo, CancellationToken cancellationToken);
    Task<IReadOnlyList<DevolucionResumenDto>> ListarDevolucionesAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>Detalle de una venta, devolución (nota de crédito), cotización o nota de débito; null si no existe.</summary>
    Task<DocumentoDetalleDto?> ObtenerDetalleAsync(Comun.Dominio.Documentos.TipoDocumento tipo, Guid id, CancellationToken cancellationToken);
}
