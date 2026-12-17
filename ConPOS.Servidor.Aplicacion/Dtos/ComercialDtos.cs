using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Servidor.Aplicacion.Dtos;

// ---------- Clientes y cuentas por cobrar ----------

public sealed record ClienteDto(
    Guid Id,
    string Nombre,
    string? Documento,
    string? Telefono,
    string? Correo,
    string? Direccion,
    TipoComprobanteFiscal TipoComprobante,
    Guid? ListaPrecioId,
    bool Activo,
    bool CreditoHabilitado,
    decimal LimiteCredito,
    int DiasCredito,
    decimal Saldo,
    decimal SaldoAFavor,
    int Puntos = 0)
{
    public decimal Disponible => Math.Max(0, LimiteCredito - Saldo);
}

/// <summary>Puntos de fidelidad de un cliente: saldo, su valor al canjear y los movimientos.</summary>
/// <param name="PorVencer">Puntos que vencen en los próximos días de aviso (30).</param>
public sealed record PuntosClienteDto(ClienteDto Cliente, int Saldo, decimal Valor, IReadOnlyList<Comun.Dominio.Repositorios.MovimientoPuntos> Movimientos,
    int Vencidos = 0, int PorVencer = 0, int MesesVencimiento = 0);

/// <summary>Una fila del reporte de puntos de fidelidad.</summary>
public sealed record PuntosPorClienteDto(
    string Cliente, string? Documento, int Ganados, int Canjeados, int Descontados, int Vencidos, int PorVencer, int Saldo, decimal Valor);

public sealed record GuardarClienteDto(
    string Nombre,
    string? Documento,
    string? Telefono,
    string? Correo,
    string? Direccion,
    TipoComprobanteFiscal TipoComprobante,
    Guid? ListaPrecioId,
    bool Activo,
    bool CreditoHabilitado,
    decimal LimiteCredito,
    int DiasCredito);

public sealed record CuentaPorCobrarDto(
    Guid Id, Guid ClienteId, string Cliente, string NumeroVenta, string? ENcf, DateTimeOffset Fecha, DateOnly Vencimiento,
    decimal Monto, decimal Saldo, int DiasVencida);

public sealed record AbonoDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string Cliente, decimal Monto, MetodoPago Metodo, string? Referencia, string Usuario, decimal SinAplicar);

public sealed record EstadoCuentaDto(ClienteDto Cliente, AntiguedadSaldos Antiguedad, IReadOnlyList<CuentaPorCobrarDto> Pendientes, IReadOnlyList<AbonoDto> Abonos);

public sealed record SaldoClienteDto(Guid ClienteId, string Cliente, AntiguedadSaldos Antiguedad);

public sealed record ResumenCuentasCobrarDto(AntiguedadSaldos Total, IReadOnlyList<SaldoClienteDto> PorCliente, IReadOnlyList<AbonoDto> AbonosRecientes);

// ---------- Cotizaciones, devoluciones y conduces (panel) ----------

public sealed record CotizacionResumenDto(
    Guid Id, string Numero, DateTimeOffset Fecha, DateOnly VenceEn, string Cliente, decimal Total, EstadoCotizacion Estado, string Usuario,
    string Caja = "", Guid? SucursalId = null);

public sealed record EmitirNotaDebitoDto(string ENcfVenta, string Concepto, decimal Total, Comun.Dominio.Catalogo.TasaItbis TasaItbis, string Motivo);

public sealed record NotaDebitoDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string NumeroVenta, string ENcfOriginal, string? ENcf, string Cliente, string Concepto, decimal Total,
    string Motivo, string Usuario, string Caja = "", Guid? SucursalId = null);

/// <summary>Detalle de un documento (venta, devolución, cotización o nota de débito) para verlo en el panel.</summary>
public sealed record DocumentoDetalleDto(
    string Titulo, IReadOnlyList<DatoDocumentoDto> Datos, IReadOnlyList<LineaDocumentoDto> Lineas, IReadOnlyList<PagoDocumentoDto> Pagos,
    decimal Subtotal, decimal Descuento, decimal Itbis, decimal Total);

public sealed record DatoDocumentoDto(string Etiqueta, string Valor);

public sealed record LineaDocumentoDto(string Codigo, string Descripcion, string Unidad, decimal Cantidad, decimal Precio, decimal Descuento, decimal Total);

public sealed record PagoDocumentoDto(string Forma, string? Referencia, decimal Monto);

public sealed record DevolucionResumenDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string NumeroVenta, string ENcfOriginal, string? ENcf, string Cliente, decimal Total,
    FormaReembolso FormaReembolso, string Motivo, string AutorizadoPor, string Caja = "", Guid? SucursalId = null);

/// <param name="EnCamino">Lo despachado en el viaje actual, aún sin entregar.</param>
public sealed record LineaConduceDto(Guid Id, string Codigo, string Descripcion, string Unidad, decimal Cantidad, decimal Entregada, decimal EnCamino = 0)
{
    public decimal Pendiente => Cantidad - Entregada;
}

public sealed record EntregaConduceDto(int Secuencia, DateTimeOffset Fecha, string RecibidoPor, string? Cedula, string Usuario, string Detalle);

/// <summary>Un punto de la línea de tiempo del conduce (estado en que quedó, quién y cuándo).</summary>
public sealed record MovimientoConduceDto(
    DateTimeOffset Fecha, TipoMovimientoConduce Tipo, EstadoConduce Estado, string Usuario, string? Detalle, int? SecuenciaEntrega);

public sealed record ConduceDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string Cliente, DestinoConduce Destino, string? Direccion, string? Contacto, string? Telefono,
    EstadoConduce Estado, IReadOnlyList<LineaConduceDto> Lineas, IReadOnlyList<EntregaConduceDto> Entregas, string NumeroVenta = "",
    IReadOnlyList<MovimientoConduceDto>? Movimientos = null, int IntentosFallidos = 0, string? Caja = null);

public sealed record RegistrarEntregaDto(string RecibidoPor, string? Cedula, IReadOnlyDictionary<Guid, decimal> Cantidades);

// ---------- Operaciones entrantes de las cajas ----------

public sealed record AbonoEntranteDto(
    Guid Id, Guid TurnoId, long Numero, DateTimeOffset Fecha, Guid ClienteId, string ClienteNombre, decimal Monto, MetodoPago Metodo,
    string? Referencia, string Usuario, IReadOnlyList<DatosAplicacion> Aplicaciones, string? CodigoCaja = null,
    Guid? FormaPagoId = null, string? FormaPagoNombre = null, int PuntosGanados = 0);

public sealed record CotizacionEntranteDto(
    Guid Id, long Numero, DateTimeOffset Fecha, int VigenciaDias, string Usuario, Guid? ClienteId, ClienteVenta Cliente,
    TipoComprobanteFiscal TipoComprobante, IReadOnlyList<DatosLineaVenta> Lineas, decimal Total, string? CodigoCaja = null);

public sealed record DevolucionEntranteDto(
    Guid Id, Guid TurnoId, long Numero, DateTimeOffset Fecha, string Usuario, string AutorizadoPor, string Motivo, Guid VentaId,
    FormaReembolso FormaReembolso, string? ENcf, IReadOnlyList<DatosLineaDevolucion> Lineas, decimal Total, string? CodigoCaja = null,
    int PuntosDescontados = 0);

/// <param name="Numero">Consecutivo del conduce en la caja; 0 si la caja es de una versión anterior (se numera aquí).</param>
public sealed record ConduceEntranteDto(
    Guid Id, Guid VentaId, DestinoConduce Destino, string? Direccion, string? Contacto, string? Telefono, IReadOnlyList<DatosLineaConduce> Lineas,
    long Numero = 0);

// ---------- Consultas en línea de las cajas ----------

public sealed record CotizacionConsultaDto(Cotizacion Cotizacion);

public sealed record VentaParaDevolucionDto(Venta Venta, IReadOnlyDictionary<Guid, DevueltoLinea> Devuelto);

/// <summary>Devolución para reimprimir su nota de crédito desde una caja.</summary>
/// <param name="Comprobante">Null si el e-CF todavía no llegó al servidor.</param>
/// <param name="Facturas">Número legible de cada cuenta a la que se aplicó.</param>
/// <param name="SaldoCliente">Saldo pendiente del cliente hoy.</param>
public sealed record AbonoParaReimprimirDto(Abono Abono, IReadOnlyDictionary<Guid, string> Facturas, decimal SaldoCliente);

public sealed record DevolucionParaReimprimirDto(Devolucion Devolucion, Venta Venta, ComprobanteFiscal? Comprobante);

/// <param name="UsadoEnOtrasCajas">Lo pagado con la nota en cajas distintas de la que consulta.</param>
public sealed record NotaCreditoSaldoDto(string ENcf, decimal Total, Guid TerminalId, string Cliente, decimal UsadoEnOtrasCajas);
