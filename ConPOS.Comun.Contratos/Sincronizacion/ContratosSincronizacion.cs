namespace ConPOS.Comun.Contratos.Sincronizacion;

// ---------------------------------------------------------------------------------------------
// PUSH: la caja envía sus operaciones pendientes (outbox) en orden de Secuencia.
// ---------------------------------------------------------------------------------------------

/// <summary>Una operación de la caja. Según <see cref="Tipo"/> viene la venta, el turno o el movimiento.</summary>
/// <param name="Id">Id de la operación en el outbox: el servidor lo usa para no procesarla dos veces.</param>
/// <param name="Secuencia">Consecutivo de la caja, sin huecos: el servidor detecta si falta alguna.</param>
public sealed record OperacionSyncRequest(
    Guid Id,
    long Secuencia,
    string Tipo,
    DateTimeOffset Fecha,
    VentaSync? Venta = null,
    TurnoSync? Turno = null,
    MovimientoCajaSync? MovimientoCaja = null,
    AbonoSync? Abono = null,
    CotizacionSync? Cotizacion = null,
    DevolucionSync? Devolucion = null,
    ConduceSync? Conduce = null,
    AnulacionCotizacionSync? AnulacionCotizacion = null,
    ClienteNuevoSync? ClienteNuevo = null);

public sealed record EnviarOperacionesRequest(IReadOnlyList<OperacionSyncRequest> Operaciones);

public static class EstadosOperacionSync
{
    public const string Procesada = "Procesada";

    /// <summary>Ya se había recibido (reintento): la caja la da por enviada.</summary>
    public const string YaRecibida = "YaRecibida";

    /// <summary>Una regla de negocio la rechazó: no se reintenta.</summary>
    public const string Rechazada = "Rechazada";
}

public sealed record ResultadoOperacionSync(Guid Id, string Estado, string? Error);

public sealed record EnviarOperacionesResponse(IReadOnlyList<ResultadoOperacionSync> Resultados);

/// <param name="Total">Total calculado por la caja: el servidor lo recalcula y debe coincidir.</param>
/// <param name="ENcf">e-NCF tomado de una secuencia asignada a esta caja (obligatorio desde la fase 8).</param>
public sealed record VentaSync(
    Guid Id,
    Guid TurnoId,
    long Numero,
    DateTimeOffset Fecha,
    Guid UsuarioId,
    string Usuario,
    string ClienteNombre,
    string? ClienteDocumento,
    int TipoComprobante,
    IReadOnlyList<LineaVentaSync> Lineas,
    IReadOnlyList<PagoVentaSync> Pagos,
    decimal Total,
    string? ENcf = null,
    Guid? ClienteId = null,
    int DiasCredito = 0,
    Guid? CotizacionId = null,
    Guid? PromocionFacturaId = null,
    string? PromocionFacturaNombre = null,
    string? CodigoCaja = null,
    int PuntosGanados = 0,
    decimal PorcentajePuntos = 1m,
    int PuntosCanjeados = 0);

public sealed record LineaVentaSync(
    Guid Id,
    Guid ProductoId,
    string Codigo,
    string Descripcion,
    Guid UnidadId,
    string Unidad,
    decimal Cantidad,
    decimal CantidadBase,
    decimal PrecioUnitario,
    decimal Importe,
    decimal DescuentoPorcentaje,
    int TasaItbis,
    string? Etiqueta,
    string? AutorizadoPor,
    Guid? ListaPrecioId = null,
    decimal DescuentoPromocion = 0,
    Guid? PromocionId = null,
    string? PromocionNombre = null,
    decimal DescuentoFactura = 0,
    bool EsServicio = false);

/// <param name="FormaPagoId">Forma del catálogo (cajas anteriores no la mandan: se toma la base del tipo).</param>
public sealed record PagoVentaSync(int Metodo, decimal Monto, string? Referencia, Guid? FormaPagoId = null, string? FormaPagoNombre = null);

/// <summary>
/// El turno completo. En "TurnoCerrado" vienen además los datos del cierre ciego: el conteo por
/// denominación y lo esperado/declarado por cada forma de pago. El cuadre real lo hace el servidor.
/// </summary>
public sealed record TurnoSync(
    Guid Id,
    Guid UsuarioId,
    string Usuario,
    string NombreUsuario,
    decimal FondoInicial,
    DateTimeOffset AbiertoEn,
    bool Cerrado,
    DateTimeOffset? CerradoEn,
    string? CerradoPor,
    decimal? EfectivoEsperado,
    decimal? TotalVendido,
    IReadOnlyList<DenominacionSync> Denominaciones,
    IReadOnlyList<CuadreMetodoSync> Metodos,
    long Numero = 0,
    string? CodigoCaja = null);

public sealed record DenominacionSync(decimal Valor, int Cantidad);

/// <summary>Lo esperado y lo declarado por el cajero (ciego) para una forma de pago, al cerrar.</summary>
public sealed record CuadreMetodoSync(int Metodo, decimal Esperado, decimal Declarado, Guid? FormaPagoId = null, string? Nombre = null);

public sealed record MovimientoCajaSync(
    Guid Id,
    Guid TurnoId,
    int Tipo,
    decimal Monto,
    string Motivo,
    string Usuario,
    string? AutorizadoPor,
    DateTimeOffset Fecha,
    Guid? SuplidorId = null);

/// <summary>Abono a cuentas por cobrar. Las aplicaciones son la propuesta de la caja; el servidor aplica con los saldos reales.</summary>
public sealed record AbonoSync(
    Guid Id, Guid TurnoId, long Numero, DateTimeOffset Fecha, Guid ClienteId, string ClienteNombre, decimal Monto, int Metodo,
    string? Referencia, string Usuario, IReadOnlyList<AplicacionAbonoSync> Aplicaciones, string? CodigoCaja = null,
    Guid? FormaPagoId = null, string? FormaPagoNombre = null, int PuntosGanados = 0);

public sealed record AplicacionAbonoSync(Guid CuentaId, decimal Monto);

public sealed record CotizacionSync(
    Guid Id, long Numero, DateTimeOffset Fecha, int VigenciaDias, string Usuario, Guid? ClienteId, string ClienteNombre,
    string? ClienteDocumento, int TipoComprobante, IReadOnlyList<LineaVentaSync> Lineas, decimal Total, string? CodigoCaja = null);

/// <summary>Cliente dado de alta en la caja (también sin conexión). El servidor lo une con el existente si el documento ya está.</summary>
public sealed record ClienteNuevoSync(
    Guid Id, string Nombre, string? Documento, string? Telefono, string? Correo, string? Direccion, int TipoComprobante);

/// <summary>Anulación de una cotización de esta caja.</summary>
public sealed record AnulacionCotizacionSync(Guid CotizacionId, string Usuario, string Motivo, DateTimeOffset Fecha);

/// <param name="Total">Total calculado por la caja: el servidor lo recalcula y debe coincidir.</param>
public sealed record DevolucionSync(
    Guid Id, Guid TurnoId, long Numero, DateTimeOffset Fecha, string Usuario, string AutorizadoPor, string Motivo, Guid VentaId,
    int FormaReembolso, string? ENcf, IReadOnlyList<LineaDevolucionSync> Lineas, decimal Total, string? CodigoCaja = null,
    int PuntosDescontados = 0);

public sealed record LineaDevolucionSync(Guid LineaVentaId, decimal Cantidad);

/// <param name="Numero">Consecutivo del conduce en la caja (CD-0101-000001); 0 si la caja es de una versión anterior.</param>
public sealed record ConduceSync(
    Guid Id, Guid VentaId, int Destino, string? Direccion, string? Contacto, string? Telefono, IReadOnlyList<LineaConduceSync> Lineas,
    long Numero = 0);

public sealed record LineaConduceSync(Guid LineaVentaId, decimal Cantidad);

// ---------------------------------------------------------------------------------------------
// LATIDO
// ---------------------------------------------------------------------------------------------

/// <param name="Secuencias">Hasta qué número usó la caja cada bloque de e-NCF (para el panel y la conciliación).</param>
public sealed record LatidoRequest(
    string VersionApp, int OperacionesPendientes, DateTimeOffset HoraCaja, long? DiscoLibreMb,
    IReadOnlyList<ConsumoSecuenciaSync>? Secuencias = null);

public sealed record ConsumoSecuenciaSync(Guid AsignacionId, long UltimaUsada);

// ---------------------------------------------------------------------------------------------
// PULL: cambios del servidor por entidad, con el cursor (ChangeVersion) de la caja.
// ---------------------------------------------------------------------------------------------

/// <param name="HayMas">Quedan más cambios: la caja vuelve a pedir desde la última versión recibida.</param>
public sealed record CambiosResponse<T>(IReadOnlyList<T> Elementos, bool HayMas);

public sealed record UnidadSync(Guid Id, string Codigo, string Nombre, bool PermiteDecimales, bool Activa, long ChangeVersion, bool Eliminado);

public sealed record CategoriaSync(Guid Id, string Nombre, bool Activa, long ChangeVersion, bool Eliminado, bool AcumulaPuntos = true);

public sealed record MotivoDevolucionSync(Guid Id, string Nombre, bool Activo, long ChangeVersion, bool Eliminado);

/// <param name="Tipo">Valor de MetodoPago: decide el comportamiento de la forma.</param>
public sealed record FormaPagoSync(Guid Id, string Nombre, int Tipo, bool Activa, long ChangeVersion, bool Eliminado);

public sealed record PoliticaDocumentoSync(Guid Id, int Tipo, string Texto, long ChangeVersion, bool Eliminado);

public sealed record MarcaSync(Guid Id, string Nombre, bool Activa, long ChangeVersion, bool Eliminado);

public sealed record ListaPrecioSync(Guid Id, string Nombre, bool EsPredeterminada, bool Activa, long ChangeVersion, bool Eliminado);

public sealed record ProductoSync(
    Guid Id,
    string Codigo,
    string? CodigoBarras,
    string Nombre,
    string? Descripcion,
    Guid CategoriaId,
    Guid? MarcaId,
    Guid UnidadBaseId,
    int TasaItbis,
    decimal StockMinimo,
    bool Activo,
    long ChangeVersion,
    bool Eliminado,
    bool EsKit = false,
    bool AcumulaPuntos = true,
    bool EsServicio = false);

/// <summary>Componente de un kit (fase 16): <paramref name="Cantidad"/> en unidad base del componente por unidad del kit.</summary>
public sealed record ComponenteKitSync(Guid Id, Guid KitId, Guid ComponenteId, decimal Cantidad, long ChangeVersion, bool Eliminado);

/// <summary>Código de barras alterno de la unidad base de un producto.</summary>
public sealed record CodigoBarrasSync(Guid Id, Guid ProductoId, string Codigo, long ChangeVersion, bool Eliminado);

/// <summary>Imagen del producto (para el POS táctil). Viaja con su propia versión, aparte del producto.</summary>
public sealed record ImagenProductoSync(
    Guid Id, Guid ProductoId, byte[] Datos, string ContentType, int Ancho, int Alto, long ChangeVersion, bool Eliminado);

public sealed record ConversionSync(Guid Id, Guid ProductoId, Guid UnidadId, decimal Factor, string? CodigoBarras, long ChangeVersion, bool Eliminado);

public sealed record PrecioSync(
    Guid Id, Guid ProductoId, Guid ListaPrecioId, decimal CantidadMinima, decimal Precio, string? Etiqueta, long ChangeVersion, bool Eliminado);

public sealed record ClienteSync(
    Guid Id, string Nombre, string? Documento, string? Telefono, string? Correo, string? Direccion, int TipoComprobante, Guid? ListaPrecioId,
    bool Activo, bool CreditoHabilitado, decimal LimiteCredito, int DiasCredito, decimal Saldo, decimal SaldoAFavor, long ChangeVersion, bool Eliminado,
    int Puntos = 0, int PuntosPorVencer = 0);

public sealed record SuplidorSync(Guid Id, string Nombre, string? Documento, bool Activo, long ChangeVersion, bool Eliminado);

public sealed record CuentaCobrarSync(
    Guid Id, Guid ClienteId, string NumeroVenta, string? ENcf, DateTimeOffset Fecha, DateOnly Vencimiento, decimal Monto, decimal Saldo,
    int Estado, long ChangeVersion, bool Eliminado, decimal PorcentajePuntos = 1m);

// ---------------------------------------------------------------------------------------------
// CONSULTAS EN LÍNEA (la caja necesita el servidor)
// ---------------------------------------------------------------------------------------------

/// <summary>Cotización hecha en otra caja, para cargarla en el POS.</summary>
public sealed record CotizacionConsultaResponse(CotizacionSync Cotizacion, int NumeroCaja, int Estado, DateOnly VenceEn);

/// <summary>Venta del servidor (de cualquier caja) para una devolución, con lo ya devuelto por línea.</summary>
public sealed record VentaDevolucionResponse(
    VentaSync Venta, Guid TerminalId, int NumeroCaja, string NumeroTexto, IReadOnlyList<DevueltoLineaSync> Devuelto);

public sealed record DevueltoLineaSync(Guid LineaVentaId, decimal Cantidad, decimal Total);

/// <summary>Nota de crédito para usarla como pago.</summary>
/// <param name="TerminalId">Caja que emitió la nota.</param>
/// <param name="UsadoEnOtrasCajas">Lo pagado con ella en cajas distintas de la que consulta (lo de la propia caja lo sabe ella).</param>
/// <summary>Devolución de cualquier caja para reimprimir su nota de crédito: la devolución, su venta y los datos fiscales.</summary>
/// <param name="NumeroCaja">Caja que hizo la devolución.</param>
/// <param name="Fiscal">Null si el comprobante todavía no llegó al servidor.</param>
public sealed record DevolucionConsultaResponse(
    DevolucionSync Devolucion, Guid TerminalId, int NumeroCaja, VentaDevolucionResponse Venta, ComprobanteImpresionSync? Fiscal);

/// <summary>Lo que hace falta del e-CF para su representación impresa (código de seguridad y QR).</summary>
public sealed record ComprobanteImpresionSync(int Estado, string CodigoSeguridad, DateTimeOffset FechaFirma, decimal MontoTotal, string? RncComprador, bool EsResumen);

/// <summary>Factura a la que se aplicó un abono: el número legible de la venta (o de la nota de débito).</summary>
public sealed record AplicacionAbonoConsulta(Guid CuentaId, string Factura, decimal Monto);

/// <summary>Recibo de ingreso de cualquier caja, para reimprimirlo como COPIA.</summary>
/// <param name="SaldoCliente">Saldo pendiente del cliente HOY en el servidor (el recibo no guarda el de ese momento).</param>
public sealed record AbonoConsultaResponse(
    Guid Id, Guid TerminalId, int NumeroCaja, string? CodigoCaja, Guid TurnoId, long Numero, DateTimeOffset Fecha, Guid ClienteId, string ClienteNombre,
    decimal Monto, int Metodo, Guid? FormaPagoId, string? FormaPagoNombre, string? Referencia, string Usuario, int PuntosGanados,
    IReadOnlyList<AplicacionAbonoConsulta> Aplicaciones, decimal SaldoCliente);

public sealed record NotaCreditoConsultaResponse(string ENcf, decimal Total, Guid TerminalId, string Cliente, decimal UsadoEnOtrasCajas);

/// <summary>Existencia confirmada del almacén de la caja.</summary>
public sealed record ExistenciaSync(Guid ProductoId, Guid AlmacenId, decimal Cantidad, long ChangeVersion);
