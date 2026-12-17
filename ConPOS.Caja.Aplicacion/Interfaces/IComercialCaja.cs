using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Interfaces;

// ---------------------------------------------------------------------------------------------
// Clientes y crédito
// ---------------------------------------------------------------------------------------------

/// <param name="SaldoConocido">
/// Saldo del servidor más las ventas a crédito de esta caja que el servidor aún no tiene, menos los abonos
/// y rebajas que todavía no se le enviaron.
/// </param>
public sealed record ClienteCajaDto(
    Guid Id,
    string Nombre,
    string? Documento,
    TipoComprobanteFiscal TipoComprobante,
    Guid? ListaPrecioId,
    bool CreditoHabilitado,
    decimal LimiteCredito,
    int DiasCredito,
    decimal SaldoServidor,
    decimal SaldoConocido,
    decimal SaldoAFavor,
    int Puntos = 0,
    int PuntosPorVencer = 0)
{
    public decimal Disponible => Math.Max(0, LimiteCredito - SaldoConocido);
}

/// <param name="PendienteDeSincronizar">Venta a crédito de esta caja que el servidor todavía no recibió.</param>
/// <param name="PorcentajePuntos">Parte de lo que se abone a esta cuenta que gana puntos de fidelidad (0 a 1).</param>
public sealed record CuentaPendienteDto(
    Guid CuentaId, string NumeroVenta, string? ENcf, DateTimeOffset Fecha, DateOnly Vencimiento, decimal Monto, decimal Saldo, bool PendienteDeSincronizar,
    decimal PorcentajePuntos = 1m);

/// <summary>Clientes replicados del servidor y su crédito (funciona sin conexión).</summary>
public interface IClientesLocales
{
    Task<IReadOnlyList<ClienteCajaDto>> BuscarAsync(string? texto, int maximo, CancellationToken cancellationToken);
    Task<ClienteCajaDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Facturas a crédito pendientes del cliente, de la más antigua a la más nueva, con el saldo conocido.</summary>
    Task<IReadOnlyList<CuentaPendienteDto>> CuentasPendientesAsync(Guid clienteId, CancellationToken cancellationToken);
}

/// <summary>Datos para dar de alta un cliente en la caja.</summary>
public sealed record DatosClienteNuevoDto(
    string Nombre, string? Documento, TipoComprobanteFiscal TipoComprobante, string? Telefono = null, string? Correo = null, string? Direccion = null);

/// <summary>Alta de clientes en la caja: funciona sin conexión; el servidor deduplica por RNC o cédula.</summary>
public interface IClientesCajaService
{
    Task<Resultado<ClienteCajaDto>> CrearAsync(DatosClienteNuevoDto datos, CancellationToken cancellationToken);
}

public sealed record AbonoRegistradoDto(Guid Id, string Numero, decimal Monto, decimal SaldoRestante, ResultadoImpresion Impresion);

/// <summary>Abonos a cuentas por cobrar en la caja (flujo 3.18): recibo de ingreso, no e-CF.</summary>
public interface ICobrosService
{
    /// <summary>Registra el abono y lo aplica a las facturas más antiguas. Requiere turno abierto.</summary>
    Task<Resultado<AbonoRegistradoDto>> RegistrarAbonoAsync(
        Guid clienteId, decimal monto, MetodoPago metodo, string? referencia, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>
    /// Igual, aplicando primero a las facturas elegidas (<paramref name="elegidas"/>, con el monto de cada una). Si el abono es
    /// mayor que lo elegido, el resto va a las demás facturas, de la más antigua a la más nueva; lo que sobre queda a favor.
    /// </summary>
    Task<Resultado<AbonoRegistradoDto>> RegistrarAbonoAsync(
        Guid clienteId, decimal monto, MetodoPago metodo, string? referencia, FormatoImpresion formato, IReadOnlyList<DatosAplicacion>? elegidas,
        CancellationToken cancellationToken, Guid? formaPagoId = null, string? formaPagoNombre = null);

    /// <summary>Recibos de esta caja cuyo número, cliente o factura contiene el texto; sin texto, los más recientes.</summary>
    Task<IReadOnlyList<ReciboResumenDto>> BuscarRecibosAsync(string? texto, CancellationToken cancellationToken);

    /// <summary>Vuelve a imprimir un recibo de esta caja como COPIA (sin abrir la gaveta) y lo audita.</summary>
    Task<ResultadoImpresion> ReimprimirReciboAsync(Guid abonoId, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>
    /// Reimprime (COPIA) un recibo por su número (RI-0101-000001, o solo el consecutivo si es de esta caja). Si no está
    /// en esta caja lo pide al servidor (requiere conexión).
    /// </summary>
    Task<ResultadoImpresion> ReimprimirReciboAsync(string numero, FormatoImpresion formato, CancellationToken cancellationToken);
}

/// <summary>Recibo de ingreso en la lista para reimprimir.</summary>
public sealed record ReciboResumenDto(Guid Id, string Numero, DateTimeOffset Fecha, string Cliente, string FormaPago, decimal Monto, string Facturas);

// ---------------------------------------------------------------------------------------------
// Cotizaciones
// ---------------------------------------------------------------------------------------------

public sealed record LineaCotizacionCajaDto(
    string Codigo, string Descripcion, Guid UnidadId, string Unidad, decimal Cantidad, decimal PrecioUnitario, decimal DescuentoPorcentaje, decimal Total,
    decimal DescuentoPromocion = 0, string? PromocionNombre = null);

/// <param name="TotalActual">Total con los precios de hoy (para saber si cambiaron).</param>
public sealed record CotizacionCajaDto(
    Guid Id,
    string Numero,
    DateTimeOffset Fecha,
    DateOnly VenceEn,
    bool Vencida,
    EstadoCotizacion Estado,
    Guid? ClienteId,
    string ClienteNombre,
    string? ClienteDocumento,
    TipoComprobanteFiscal TipoComprobante,
    IReadOnlyList<LineaCotizacionCajaDto> Lineas,
    decimal Total,
    decimal TotalActual,
    bool DeOtraCaja)
{
    public bool PreciosCambiaron => TotalActual != Total;
}

public sealed record CotizacionResumenCajaDto(Guid Id, string Numero, DateTimeOffset Fecha, DateOnly VenceEn, string Cliente, decimal Total, EstadoCotizacion Estado);

public sealed record CotizacionRegistradaDto(Guid Id, string Numero, decimal Total, DateOnly VenceEn, ResultadoImpresion Impresion);

public interface ICotizacionService
{
    /// <summary>Guarda la venta en curso como cotización (no mueve inventario ni usa e-NCF), la imprime y limpia la venta.</summary>
    Task<Resultado<CotizacionRegistradaDto>> CrearDesdeVentaAsync(FormatoImpresion formato, CancellationToken cancellationToken);

    Task<IReadOnlyList<CotizacionResumenCajaDto>> ListarAsync(CancellationToken cancellationToken);

    /// <summary>Busca en esta caja y, si no está, en el servidor (cotización de otra caja).</summary>
    Task<Resultado<CotizacionCajaDto>> BuscarAsync(string numero, CancellationToken cancellationToken);

    /// <summary>
    /// Carga la cotización en la venta en curso. Si venció se recotiza con los precios de hoy; si no, se usan
    /// los cotizados o los actuales según <paramref name="usarPreciosCotizados"/>.
    /// </summary>
    Task<ResultadoOperacion> CargarEnVentaAsync(CotizacionCajaDto cotizacion, bool usarPreciosCotizados, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirAsync(Guid id, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>Anula una cotización de esta caja (vigente o vencida). Se envía al servidor al sincronizar.</summary>
    Task<ResultadoOperacion> AnularAsync(Guid id, string motivo, CancellationToken cancellationToken);
}

// ---------------------------------------------------------------------------------------------
// Devoluciones
// ---------------------------------------------------------------------------------------------

public sealed record LineaParaDevolverDto(
    Guid LineaVentaId, string Codigo, string Descripcion, string Unidad, decimal Vendido, decimal Devuelto, decimal PrecioUnitario, decimal Total)
{
    public decimal Disponible => Vendido - Devuelto;
}

public sealed record VentaParaDevolverDto(
    Guid VentaId,
    string Numero,
    string ENcf,
    DateTimeOffset Fecha,
    string Cliente,
    bool EsCredito,
    decimal Total,
    IReadOnlyList<LineaParaDevolverDto> Lineas,
    bool DeOtraCaja);

public sealed record DevolucionRegistradaDto(
    Guid Id, string Numero, string? ENcf, decimal Total, FormaReembolso Forma, ResultadoImpresion Impresion, string? AvisoFiscal);

/// <summary>Devoluciones con nota de crédito E34 (flujo 3.11).</summary>
public interface IDevolucionService
{
    /// <summary>
    /// Busca por número de venta de esta caja (FAC-0101-000015) o por e-NCF. Una venta de otra caja solo se puede
    /// devolver con conexión al servidor.
    /// </summary>
    Task<Resultado<VentaParaDevolverDto>> BuscarVentaAsync(string texto, CancellationToken cancellationToken);

    Task<Resultado<DevolucionRegistradaDto>> RegistrarAsync(
        VentaParaDevolverDto venta, IReadOnlyList<DatosLineaDevolucion> lineas, string motivo, string? pinSupervisor,
        FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>Las devoluciones del turno abierto de esta caja (vacío si no hay turno).</summary>
    Task<IReadOnlyList<DevolucionResumenDto>> ListarDelTurnoAsync(CancellationToken cancellationToken);

    /// <summary>Vuelve a imprimir la nota de crédito marcada como COPIA (sin abrir la gaveta) y lo audita.</summary>
    Task<ResultadoImpresion> ReimprimirAsync(Guid devolucionId, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>
    /// Reimprime (COPIA) la nota de crédito de cualquier devolución, buscada por número (DEV-0101-000001, o solo el
    /// consecutivo si es de esta caja) o por e-NCF. Si no está en esta caja la pide al servidor (requiere conexión).
    /// </summary>
    Task<ResultadoImpresion> ReimprimirAsync(string numeroOENcf, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>
    /// Notas de crédito de esta caja (de cualquier turno) cuyo número, e-NCF, factura o cliente contiene el texto;
    /// sin texto, las del turno. La más reciente primero.
    /// </summary>
    Task<IReadOnlyList<DevolucionResumenDto>> BuscarNotasAsync(string? texto, CancellationToken cancellationToken);

    /// <summary>Detalle de una nota de esta caja, con lo vendido y lo ya devuelto de cada línea.</summary>
    Task<Resultado<NotaCreditoDetalleDto>> ObtenerDetalleAsync(Guid devolucionId, CancellationToken cancellationToken);

    /// <summary>Detalle por número completo o e-NCF: de esta caja o, si no está, del servidor (requiere conexión).</summary>
    Task<Resultado<NotaCreditoDetalleDto>> ObtenerDetalleAsync(string numeroOENcf, CancellationToken cancellationToken);
}

// ---------------------------------------------------------------------------------------------
// Conduces y opciones del cobro
// ---------------------------------------------------------------------------------------------

/// <param name="LineaId">Id de la línea de la venta en curso.</param>
public sealed record LineaConduceEnCurso(Guid LineaId, decimal Cantidad);

public sealed record DatosConduceDto(DestinoConduce Destino, string? Direccion, string? Contacto, string? Telefono, IReadOnlyList<LineaConduceEnCurso> Lineas);

/// <param name="PinSupervisor">Autoriza una venta a crédito fuera de límite, sin crédito habilitado o sin conexión por encima del tope.</param>
/// <param name="Conduce">Mercancía que el cliente no se lleva: se genera el conduce de despacho.</param>
public sealed record OpcionesCobro(string? PinSupervisor = null, DatosConduceDto? Conduce = null);

/// <summary>Consultas que necesitan el servidor (cotización de otra caja, venta para una devolución).</summary>
public interface IConsultasServidor
{
    /// <summary>Null si no existe. Falla si no hay conexión.</summary>
    Task<Resultado<Comun.Contratos.Sincronizacion.CotizacionConsultaResponse?>> ObtenerCotizacionAsync(string numero, CancellationToken cancellationToken);

    Task<Resultado<Comun.Contratos.Sincronizacion.VentaDevolucionResponse?>> ObtenerVentaAsync(string encf, CancellationToken cancellationToken);

    /// <summary>Null si no existe. Falla si no hay conexión.</summary>
    Task<Resultado<Comun.Contratos.Sincronizacion.NotaCreditoConsultaResponse?>> ObtenerNotaCreditoAsync(string encf, CancellationToken cancellationToken);

    /// <summary>Null si no existe. Falla si no hay conexión.</summary>
    Task<Resultado<Comun.Contratos.Sincronizacion.DevolucionConsultaResponse?>> ObtenerDevolucionAsync(string texto, CancellationToken cancellationToken);

    /// <summary>Recibo de ingreso de otra caja. Null si no existe. Falla si no hay conexión.</summary>
    Task<Resultado<Comun.Contratos.Sincronizacion.AbonoConsultaResponse?>> ObtenerAbonoAsync(string numero, CancellationToken cancellationToken);

    /// <summary>Pide al servidor enviar un PDF por correo (requiere conexión).</summary>
    Task<ResultadoOperacion> EnviarCorreoAsync(Comun.Contratos.Sistema.EnviarCorreoRequest solicitud, CancellationToken cancellationToken);
}

/// <summary>Envío de la factura en PDF por correo: la caja genera el PDF y el servidor lo envía.</summary>
public interface ICorreoCaja
{
    Task<ResultadoOperacion> EnviarVentaAsync(Guid ventaId, string correo, CancellationToken cancellationToken);
}
