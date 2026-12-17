using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Clientes y cuentas por cobrar (flujos 3.8 y 3.18).</summary>
public interface IClienteService
{
    Task<IReadOnlyList<ClienteDto>> ListarAsync(string? texto, int maximo, CancellationToken cancellationToken);
    Task<ClienteDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<Guid> CrearAsync(GuardarClienteDto dto, CancellationToken cancellationToken);
    Task ActualizarAsync(Guid id, GuardarClienteDto dto, CancellationToken cancellationToken);
    Task<EstadoCuentaDto?> ObtenerEstadoCuentaAsync(Guid id, CancellationToken cancellationToken);
    Task<ResumenCuentasCobrarDto> ResumirCuentasCobrarAsync(CancellationToken cancellationToken);

    /// <summary>Puntos de fidelidad del cliente con su historial; null si no existe.</summary>
    Task<PuntosClienteDto?> ObtenerPuntosAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Recalcula el saldo de puntos de los clientes con el vencimiento del día (lo corre el servidor cada hora) y
    /// guarda los que cambiaron, para que lleguen a las cajas. Devuelve cuántos cambiaron.
    /// </summary>
    Task<int> ActualizarVencimientoPuntosAsync(CancellationToken cancellationToken);

    /// <summary>Puntos de cada cliente con movimientos (para el reporte), de mayor a menor saldo.</summary>
    Task<IReadOnlyList<PuntosPorClienteDto>> ResumirPuntosAsync(CancellationToken cancellationToken);
}

/// <summary>Despachos / conduces (flujo 3.15): el almacén entrega lo pendiente.</summary>
public interface IDespachoService
{
    Task<IReadOnlyList<ConduceDto>> ListarAsync(bool soloPendientes, CancellationToken cancellationToken);
    /// <summary>Pendiente → Despachado con las cantidades que salen por artículo (para envío o listas para retirar).</summary>
    Task<ConduceDto> DespacharAsync(Guid conduceId, IReadOnlyDictionary<Guid, decimal> cantidades, CancellationToken cancellationToken);

    /// <summary>Despachado → Pendiente: no se entregó; el motivo queda en la línea de tiempo.</summary>
    Task<ConduceDto> VolverAPendienteAsync(Guid conduceId, string motivo, CancellationToken cancellationToken);

    /// <summary>Cierra el conduce despachado con la entrega (quién recibe y cédula); si es parcial vuelve a Pendiente.</summary>
    Task<ConduceDto> RegistrarEntregaAsync(Guid conduceId, RegistrarEntregaDto dto, CancellationToken cancellationToken);

    /// <summary>
    /// Comprobante de entrega (carta o térmico) que firma el cliente; null si no existe esa entrega. Con secuencia 0
    /// sale el comprobante "para firmar" del conduce despachado: lo pendiente y los espacios en blanco de quien recibe.
    /// </summary>
    Task<ArchivoDto?> ComprobanteEntregaAsync(Guid conduceId, int secuencia, FormatoComprobante formato, CancellationToken cancellationToken);
}

/// <summary>Consultas que las cajas hacen en línea (requieren conexión con el servidor).</summary>
public interface IConsultasCajaService
{
    /// <summary>Cotización de cualquier caja por su número (COT-0101-000005, o el viejo COT-C2-000005).</summary>
    Task<Cotizacion?> ObtenerCotizacionAsync(string numero, CancellationToken cancellationToken);

    /// <summary>Venta de cualquier caja, por su e-NCF, con lo ya devuelto de cada línea.</summary>
    Task<VentaParaDevolucionDto?> ObtenerVentaParaDevolucionAsync(string encf, CancellationToken cancellationToken);

    /// <summary>Nota de crédito de cualquier caja, con lo que otras cajas (no la que consulta) ya pagaron con ella.</summary>
    Task<NotaCreditoSaldoDto?> ObtenerNotaCreditoAsync(string encf, Guid terminalConsulta, CancellationToken cancellationToken);

    /// <summary>Devolución de cualquier caja por número o e-NCF, con su venta y su e-CF, para reimprimirla.</summary>
    Task<DevolucionParaReimprimirDto?> ObtenerDevolucionAsync(string texto, CancellationToken cancellationToken);

    /// <summary>Recibo de ingreso de cualquier caja por su número completo, para reimprimirlo.</summary>
    Task<AbonoParaReimprimirDto?> ObtenerAbonoAsync(string numero, CancellationToken cancellationToken);
}
