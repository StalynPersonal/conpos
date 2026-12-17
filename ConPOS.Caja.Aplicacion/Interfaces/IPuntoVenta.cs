using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Persistencia del punto de venta en SQLite. Cada operación se guarda en una sola transacción.</summary>
public interface IPosLocal
{
    Task<Turno?> ObtenerTurnoAbiertoAsync(CancellationToken cancellationToken);

    Task<Turno?> ObtenerTurnoAsync(Guid turnoId, CancellationToken cancellationToken);

    /// <summary>
    /// En una transacción: toma el siguiente número de turno de la caja, crea el turno con <paramref name="crear"/>
    /// y guarda su operación pendiente. Falla si la caja ya tiene un turno abierto.
    /// </summary>
    Task<Turno> GuardarAperturaAsync(Func<long, Turno> crear, CancellationToken cancellationToken);

    Task GuardarMovimientoCajaAsync(MovimientoCaja movimiento, CancellationToken cancellationToken);

    /// <summary>
    /// En una transacción: toma el siguiente número de venta de la caja, crea la venta con
    /// <paramref name="crear"/>, le asigna el próximo e-NCF de su tipo, registra la salida de inventario
    /// de cada línea y la operación pendiente. Sin e-NCF disponible no se guarda nada.
    /// </summary>
    Task<Venta> GuardarVentaAsync(Func<long, Venta> crear, CancellationToken cancellationToken);

    /// <summary>Igual que la anterior; además guarda el conduce de despacho (si hay) y marca facturada la cotización de origen.</summary>
    /// <remarks>El conduce recibe la venta y su número (el siguiente consecutivo de conduces de la caja).</remarks>
    Task<Venta> GuardarVentaAsync(Func<long, Venta> crear, Func<Venta, long, Conduce?>? conduce, CancellationToken cancellationToken);

    /// <summary>Número que tomaría la próxima venta (solo lectura, no consume nada). Misma cuenta que GuardarVentaAsync.</summary>
    Task<long> ProximoNumeroVentaAsync(CancellationToken cancellationToken);

    /// <summary>Abono con el siguiente número de recibo de la caja y su operación pendiente.</summary>
    Task<Abono> GuardarAbonoAsync(Func<long, Abono> crear, CancellationToken cancellationToken);

    Task<Cotizacion> GuardarCotizacionAsync(Func<long, Cotizacion> crear, CancellationToken cancellationToken);

    /// <summary>Suplidores activos replicados del servidor (para el pago en efectivo desde la caja).</summary>
    Task<IReadOnlyList<SuplidorCajaDto>> ListarSuplidoresAsync(CancellationToken cancellationToken);

    /// <summary>Guarda el cliente dado de alta en la caja y deja la operación pendiente para el servidor.</summary>
    Task GuardarClienteNuevoAsync(Cliente cliente, DateTimeOffset fecha, CancellationToken cancellationToken);

    /// <summary>Anula la cotización de esta caja y deja la operación pendiente para el servidor.</summary>
    Task<Cotizacion> AnularCotizacionAsync(Guid id, string usuario, string motivo, DateTimeOffset fecha, CancellationToken cancellationToken);

    /// <summary>
    /// En una transacción: siguiente número de devolución, e-NCF E34, reingreso de inventario por línea y
    /// operación pendiente. Sin e-NCF E34 disponible no se guarda nada. <paramref name="crear"/> recibe las
    /// devoluciones que esta caja ya tiene de esa venta, leídas dentro de la transacción (con el bloqueo de
    /// escritura): así dos devoluciones a la vez no pueden pasar ambas lo vendido.
    /// </summary>
    Task<Devolucion> GuardarDevolucionAsync(
        string encfVenta, Func<long, IReadOnlyList<DevolucionLocal>, Devolucion> crear, CancellationToken cancellationToken);

    Task<Abono?> ObtenerAbonoAsync(Guid id, CancellationToken cancellationToken);
    Task<Cotizacion?> ObtenerCotizacionAsync(Guid id, CancellationToken cancellationToken);
    Task<Cotizacion?> ObtenerCotizacionPorNumeroAsync(long numero, CancellationToken cancellationToken);
    Task<IReadOnlyList<Cotizacion>> ListarCotizacionesAsync(int maximo, CancellationToken cancellationToken);
    Task<Devolucion?> ObtenerDevolucionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Devolución de esta caja, con sus líneas, por el e-NCF de su nota, por su número (DEV-0101-000001) o solo
    /// por el consecutivo. Null si no está aquí.
    /// </summary>
    Task<Devolucion?> BuscarDevolucionAsync(string numeroOENcf, CancellationToken cancellationToken);

    /// <summary>Devolución de esta caja cuya nota de crédito tiene ese e-NCF.</summary>
    Task<Devolucion?> ObtenerDevolucionPorENcfAsync(string encf, CancellationToken cancellationToken);

    /// <summary>Lo pagado en esta caja con la nota de crédito de ese e-NCF.</summary>
    Task<decimal> UsadoComoPagoAsync(string encfNota, CancellationToken cancellationToken);
    Task<Conduce?> ObtenerConduceDeVentaAsync(Guid ventaId, CancellationToken cancellationToken);

    /// <summary>Venta de esta caja por su número (FAC-0101-000015) o su e-NCF.</summary>
    Task<Venta?> BuscarVentaAsync(string numeroOENcf, CancellationToken cancellationToken);

    /// <summary>Las devoluciones de esta caja de la venta con ese e-NCF (y si ya se enviaron al servidor).</summary>
    Task<IReadOnlyList<DevolucionLocal>> DevolucionesDeVentaAsync(string encfVenta, CancellationToken cancellationToken);

    Task<CuadreTurno> CalcularCuadreAsync(Turno turno, CancellationToken cancellationToken);

    Task<IReadOnlyList<MovimientoCajaDto>> ListarMovimientosCajaAsync(Guid turnoId, CancellationToken cancellationToken);

    /// <summary>Carga el turno, le aplica <paramref name="cerrar"/> y guarda el cierre con su operación pendiente.</summary>
    Task<Turno> CerrarTurnoAsync(Guid turnoId, Action<Turno> cerrar, CancellationToken cancellationToken);

    Task<IReadOnlyList<VentaResumenDto>> ListarVentasAsync(Guid turnoId, CancellationToken cancellationToken);

    /// <summary>Las devoluciones registradas en ese turno, la más reciente primero.</summary>
    Task<IReadOnlyList<DevolucionResumenDto>> ListarDevolucionesAsync(Guid turnoId, CancellationToken cancellationToken);

    /// <summary>Devoluciones de esta caja cuyo número, e-NCF, factura, e-NCF de la venta o cliente contiene el texto.</summary>
    Task<IReadOnlyList<DevolucionResumenDto>> BuscarDevolucionesAsync(string texto, int maximo, CancellationToken cancellationToken);

    /// <summary>Recibos de esta caja cuyo número, cliente o factura contiene el texto (sin texto, los más recientes).</summary>
    Task<IReadOnlyList<ReciboResumenDto>> BuscarAbonosAsync(string? texto, int maximo, CancellationToken cancellationToken);

    /// <summary>Recibo de esta caja por su número completo (RI-0101-000001) o solo el consecutivo. Null si no está.</summary>
    Task<Abono?> BuscarAbonoAsync(string numero, CancellationToken cancellationToken);

    Task<Venta?> ObtenerVentaAsync(Guid ventaId, CancellationToken cancellationToken);

    Task<MovimientoCaja?> ObtenerMovimientoCajaAsync(Guid movimientoId, CancellationToken cancellationToken);

    /// <summary>Operaciones que el servidor aún no confirmó (se envían en la fase 7).</summary>
    Task<int> ContarOperacionesPendientesAsync(CancellationToken cancellationToken);
}

public interface IParametrosLocales
{
    Task<ParametrosCajaDto> ObtenerAsync(CancellationToken cancellationToken);
    /// <summary>Guarda la configuración de la caja. Si ya llegaron del servidor, no cambia los tres parámetros que fija él.</summary>
    Task GuardarAsync(ParametrosCajaDto parametros, CancellationToken cancellationToken);

    /// <summary>Guarda el desfase del reloj medido contra el servidor (vale también sin conexión, hasta la próxima medición).</summary>
    Task RegistrarDesfaseAsync(TimeSpan desfase, DateTimeOffset medidoEn, CancellationToken cancellationToken);

    /// <summary>Aplica los parámetros que fija el servidor (en cada sincronización).</summary>
    Task AplicarDelServidorAsync(
        decimal toleranciaCierre, bool permitirExistenciaNegativa, bool precioIncluyeItbis, bool mostrarEsperadoCierre,
        ConPOS.Comun.Dominio.Clientes.ProgramaPuntos? puntos, CancellationToken cancellationToken);
}

/// <summary>Autorización de operaciones sensibles con el PIN de un supervisor (funciona sin conexión).</summary>
public interface IAutorizacionService
{
    /// <summary>Devuelve el usuario del supervisor que autoriza, o el error. Todo intento queda auditado.</summary>
    /// <param name="porcentajeDescuento">Solo en descuentos: el supervisor aprueba hasta su propio tope (si tiene uno).</param>
    Task<Resultado<string>> AutorizarAsync(string? pin, string operacion, string? detalle, CancellationToken cancellationToken,
        decimal? porcentajeDescuento = null);
}

public interface ITurnoService
{
    Task<Turno?> ObtenerAbiertoAsync(CancellationToken cancellationToken);

    Task<ResultadoOperacion> AbrirAsync(decimal fondoInicial, CancellationToken cancellationToken);

    /// <summary>Indica si el usuario actual necesita PIN de supervisor para registrar movimientos de caja.</summary>
    bool MovimientoRequiereAutorizacion();

    Task<Resultado<Guid>> RegistrarMovimientoAsync(
        TipoMovimientoCaja tipo, decimal monto, string motivo, string? pinSupervisor, CancellationToken cancellationToken);

    /// <summary>Igual; en un pago a suplidor, <paramref name="suplidorId"/> es obligatorio.</summary>
    Task<Resultado<Guid>> RegistrarMovimientoAsync(
        TipoMovimientoCaja tipo, decimal monto, string motivo, string? pinSupervisor, Guid? suplidorId, CancellationToken cancellationToken);

    Task<ResumenTurnoDto?> ObtenerResumenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Cierre ciego: el cajero manda el conteo de efectivo y lo declarado por cada forma de pago no-efectivo
    /// (tarjeta, transferencia, cheque). No ve lo esperado ni la diferencia; el cuadre real se hace en el
    /// servidor. El turno queda pendiente de cuadre.
    /// </summary>
    Task<Resultado<Guid>> CerrarAsync(
        IReadOnlyCollection<ConteoDenominacion> conteo, decimal? efectivoContado,
        IReadOnlyDictionary<MetodoPago, decimal> declaradoNoEfectivo, CancellationToken cancellationToken);

    /// <param name="declaradoPorForma">Lo declarado por cada forma de pago del catálogo (tarjeta, transferencia, cheque).</param>
    Task<Resultado<Guid>> CerrarPorFormaAsync(
        IReadOnlyCollection<ConteoDenominacion> conteo, decimal? efectivoContado,
        IReadOnlyDictionary<Guid, decimal> declaradoPorForma, CancellationToken cancellationToken);

    /// <summary>
    /// Formas que el cajero debe declarar al cerrar: las activas de tarjeta, transferencia y cheque, más las que
    /// tuvieron cobros en el turno aunque hoy estén inactivas. No dice cuánto se espera de cada una (cierre ciego).
    /// </summary>
    Task<IReadOnlyList<FormaPagoCajaDto>> FormasADeclararAsync(CancellationToken cancellationToken);
}

/// <summary>Línea de la venta que el cajero está armando.</summary>
public sealed record LineaEnCurso(
    Guid Id,
    ProductoVentaDto Producto,
    UnidadVentaDto Unidad,
    decimal Cantidad,
    ResultadoPrecio Precio,
    decimal DescuentoPorcentaje,
    string? AutorizadoPor,
    bool PrecioCotizado = false,
    decimal? ImporteDetalle = null,
    decimal DescuentoPromocion = 0,
    Guid? PromocionId = null,
    string? PromocionNombre = null,
    decimal DescuentoFactura = 0,
    decimal DescuentoCotizadoPorUnidad = 0)
{
    public decimal Importe => Precio.Total;

    /// <summary>Descuento manual: el porcentaje se aplica sobre lo que queda después de la promoción (igual que LineaVenta).</summary>
    public decimal DescuentoManual => Montos.Redondear((Importe - DescuentoPromocion) * DescuentoPorcentaje / 100m);

    public decimal Descuento => DescuentoPromocion + DescuentoManual + Math.Min(DescuentoFactura, Importe - DescuentoPromocion - DescuentoManual);
    public decimal Total => Importe - Descuento;

    /// <summary>Lo que queda tras la promoción de línea y el descuento manual (base de la promoción por monto de factura).</summary>
    public decimal NetoSinFactura => Importe - DescuentoPromocion - DescuentoManual;
}

/// <param name="Ahorro">Lo que el cliente ahorra con promociones (de línea y de factura).</param>
public sealed record TotalesVenta(decimal Subtotal, decimal Descuento, decimal Itbis, decimal Total, decimal Articulos, decimal Ahorro = 0);

/// <summary>Venta en curso (el "carrito"). Es una sola por caja y sobrevive al cambiar de pantalla.</summary>
public interface IVentaEnCurso
{
    IReadOnlyList<LineaEnCurso> Lineas { get; }
    ClienteVenta Cliente { get; }
    TipoComprobanteFiscal TipoComprobante { get; }

    /// <summary>Cliente registrado (para crédito y lista de precios), o null si es consumidor o datos sueltos.</summary>
    ClienteCajaDto? ClienteRegistrado { get; }

    /// <summary>Cotización cargada en la venta (se marca facturada al cobrar).</summary>
    Guid? CotizacionId { get; }

    string? CotizacionNumero { get; }

    /// <summary>Promoción por monto de factura aplicada a la venta (fase 15), si alguna.</summary>
    Guid? PromocionFacturaId { get; }

    string? PromocionFacturaNombre { get; }
    TotalesVenta Totales { get; }
    bool EstaVacia { get; }

    event Action? Cambio;

    /// <summary>Agrega el producto; si ya está con la misma unidad, suma la cantidad y recalcula el escalón de precio.</summary>
    Task<ResultadoOperacion> AgregarAsync(ProductoVentaDto producto, decimal cantidad, Guid unidadId, CancellationToken cancellationToken);

    Task<ResultadoOperacion> CambiarCantidadAsync(Guid lineaId, decimal cantidad, CancellationToken cancellationToken);
    void Quitar(Guid lineaId);

    /// <summary>Aplica el descuento a una línea, o a todas si <paramref name="lineaId"/> es null. Lo valida IPuntoVentaService.</summary>
    void AplicarDescuento(Guid? lineaId, decimal porcentaje, string? autorizadoPor);

    /// <summary>Base sin ITBIS sobre la que opera el descuento del alcance (una línea, o toda la venta si es null), antes del descuento manual.</summary>
    decimal BaseDescuentoSinItbis(Guid? lineaId);

    ResultadoOperacion EstablecerCliente(string? nombre, string? documento, TipoComprobanteFiscal tipo);

    /// <summary>Cliente registrado: toma sus datos y su lista de precios (recalcula los precios no cotizados).</summary>
    Task<ResultadoOperacion> EstablecerClienteRegistradoAsync(ClienteCajaDto cliente, TipoComprobanteFiscal tipo, CancellationToken cancellationToken);

    /// <summary>Reemplaza la venta por las líneas de una cotización (con su precio fijo o con el de hoy).</summary>
    Task<ResultadoOperacion> CargarCotizacionAsync(
        Guid cotizacionId, string numero, IReadOnlyList<(ProductoVentaDto Producto, LineaCotizacionCajaDto Linea)> lineas, bool usarPreciosCotizados,
        CancellationToken cancellationToken);

    void Limpiar();
}

public sealed record SuplidorCajaDto(Guid Id, string Nombre, string? Documento);

public sealed record VentaSuspendidaDto(Guid Id, DateTimeOffset Fecha, string Usuario, string Cliente, decimal Total, int Articulos, string? Nota);

/// <summary>Ventas en curso apartadas para atender a otro cliente (solo en esta caja).</summary>
public interface IVentasSuspendidasService
{
    /// <summary>Guarda la venta en curso y la deja vacía.</summary>
    Task<ResultadoOperacion> SuspenderAsync(string? nota, CancellationToken cancellationToken);

    Task<IReadOnlyList<VentaSuspendidaDto>> ListarAsync(CancellationToken cancellationToken);

    /// <summary>La vuelve a armar en la venta en curso (que debe estar vacía) y la quita de las suspendidas.</summary>
    Task<ResultadoOperacion> RecuperarAsync(Guid id, CancellationToken cancellationToken);

    Task DescartarAsync(Guid id, CancellationToken cancellationToken);
}

/// <param name="Datos">Cliente y líneas en JSON (los arma VentasSuspendidasService).</param>
public sealed record VentaSuspendidaLocal(
    Guid Id, DateTimeOffset Fecha, string Usuario, string Cliente, decimal Total, int Articulos, string? Nota, string Datos);

public interface IVentasSuspendidasLocal
{
    Task GuardarAsync(VentaSuspendidaLocal venta, CancellationToken cancellationToken);
    Task<IReadOnlyList<VentaSuspendidaLocal>> ListarAsync(CancellationToken cancellationToken);
    Task<VentaSuspendidaLocal?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task EliminarAsync(Guid id, CancellationToken cancellationToken);
}

/// <summary>Bloqueo de la emisión fiscal por reloj desfasado.</summary>
public interface IGuardiaReloj
{
    /// <summary>El motivo, o null si se puede emitir.</summary>
    Task<string?> MotivoBloqueoAsync(CancellationToken cancellationToken);
}

public interface IPuntoVentaService
{
    Task<bool> DescuentoRequiereAutorizacionAsync(decimal porcentaje, CancellationToken cancellationToken);

    /// <summary>D3: la línea (o alguna, si es toda la venta) ya tiene promoción: el descuento manual requiere supervisor.</summary>
    bool DescuentoSobrePromocion(Guid? lineaId);

    /// <summary>Base sin ITBIS del alcance (una línea, o toda la venta si es null) para convertir un descuento en monto a porcentaje.</summary>
    decimal BaseDescuentoSinItbis(Guid? lineaId);

    /// <summary>
    /// Tope de descuento del cajero logueado: <c>RequiereAutorizacionSiempre</c> = cualquier descuento pide PIN;
    /// si no, <c>TopePorcentaje</c> es el máximo que aplica sin PIN (null = sin límite).
    /// </summary>
    (bool RequiereAutorizacionSiempre, decimal? TopePorcentaje) TopeDescuentoActual();

    /// <summary>Si el servidor no permite vender en negativo y la venta deja algún producto sin existencia: el motivo.</summary>
    Task<string?> MotivoSinExistenciaAsync(CancellationToken cancellationToken);

    /// <summary>Número que tendría la próxima factura (p. ej. FAC-0101-000326), solo para mostrarlo; no reserva ni consume nada. Null si la caja no está registrada.</summary>
    Task<string?> ProximoNumeroFacturaAsync(CancellationToken cancellationToken);

    Task<ResultadoOperacion> AplicarDescuentoAsync(Guid? lineaId, decimal porcentaje, string? pinSupervisor, CancellationToken cancellationToken);

    /// <summary>Registra la venta en curso con sus pagos y la imprime. La venta queda guardada aunque falle la impresión.</summary>
    Task<Resultado<VentaRegistradaDto>> CobrarAsync(IReadOnlyList<DatosPago> pagos, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>
    /// Para mostrar los puntos que gana la venta en curso: el programa y la parte del total que acumula (0 a 1).
    /// Gana <c>Programa.Calcular((total - crédito - puntos) × Porcentaje)</c>; lo a crédito gana al pagarse y lo
    /// pagado con puntos no gana.
    /// Null sin cliente registrado o con el programa inactivo.
    /// </summary>
    Task<(ConPOS.Comun.Dominio.Clientes.ProgramaPuntos Programa, decimal Porcentaje)?> PuntosVentaEnCursoAsync(CancellationToken cancellationToken);

    /// <summary>Cobro con PIN de supervisor para el crédito y conduce de despacho.</summary>
    Task<Resultado<VentaRegistradaDto>> CobrarAsync(IReadOnlyList<DatosPago> pagos, FormatoImpresion formato, OpcionesCobro opciones, CancellationToken cancellationToken);

    /// <summary>
    /// Por qué la parte a crédito necesita PIN de supervisor (sin crédito habilitado, supera el límite o
    /// supera el tope sin conexión), o null si no lo necesita.
    /// </summary>
    Task<string?> MotivoAutorizacionCreditoAsync(decimal montoCredito, CancellationToken cancellationToken);

    /// <summary>
    /// Cuánto queda de una nota de crédito para usarla como pago. Una nota de esta caja se puede usar sin conexión;
    /// una de otra caja necesita el servidor para saber su saldo.
    /// </summary>
    Task<Resultado<NotaCreditoDisponibleDto>> ConsultarNotaCreditoAsync(string encf, CancellationToken cancellationToken);
}

public interface IServicioImpresion
{
    Task<ResultadoImpresion> ImprimirVentaAsync(Guid ventaId, FormatoImpresion formato, bool esCopia, bool abrirGaveta, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirCierreAsync(Guid turnoId, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirMovimientoCajaAsync(Guid movimientoId, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirAbonoAsync(Guid abonoId, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>Copia (COPIA, sin gaveta) de un recibo de esta caja, con el saldo del cliente de hoy. Se audita.</summary>
    Task<ResultadoImpresion> ReimprimirAbonoAsync(Guid abonoId, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>Copia de un recibo de otra caja (lo trajo el servidor), con sus facturas y el saldo de hoy.</summary>
    Task<ResultadoImpresion> ImprimirCopiaAbonoAsync(
        Abono abono, IReadOnlyDictionary<Guid, string> facturas, decimal saldoCliente, FormatoImpresion formato, CancellationToken cancellationToken);

    /// <summary>PDF de la venta (representación impresa, sin "COPIA") en un archivo temporal, para enviarlo por correo.</summary>
    Task<Resultado<string>> GenerarPdfVentaAsync(Guid ventaId, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirCotizacionAsync(Guid cotizacionId, FormatoImpresion formato, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirDevolucionAsync(Guid devolucionId, FormatoImpresion formato, bool esCopia, bool abrirGaveta, CancellationToken cancellationToken);

    /// <summary>Copia de la nota de crédito de una devolución que no está en esta caja (la trajo el servidor).</summary>
    Task<ResultadoImpresion> ImprimirCopiaDevolucionAsync(Devolucion devolucion, DatosFiscalesImpresionDto? fiscal, FormatoImpresion formato, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirConduceAsync(Guid ventaId, FormatoImpresion formato, CancellationToken cancellationToken);

    Task<ResultadoImpresion> AbrirGavetaAsync(CancellationToken cancellationToken);

    /// <summary>Página de prueba con los parámetros indicados (aún sin guardar).</summary>
    Task<ResultadoImpresion> ImprimirPruebaAsync(ParametrosCajaDto parametros, CancellationToken cancellationToken);

    IReadOnlyList<string> ImpresorasInstaladas();
}

/// <summary>Impresora térmica de tickets (ESC/POS) y su gaveta de dinero.</summary>
public interface IImpresoraTermica
{
    Task ImprimirAsync(string impresora, DocumentoTexto documento, bool abrirGaveta, CancellationToken cancellationToken);

    Task AbrirGavetaAsync(string impresora, CancellationToken cancellationToken);
}

/// <summary>Guardado del documento en PDF y lista de impresoras instaladas.</summary>
public interface IImpresoraPaginas
{
    IReadOnlyList<string> ImpresorasInstaladas();

    Task GuardarPdfAsync(ContenidoPagina contenido, string ruta, CancellationToken cancellationToken);
}

/// <summary>Una devolución de esta caja: lo devuelto por línea de la venta y si ya se envió al servidor.</summary>
public sealed record DevolucionLocal(Guid Id, bool Enviada, IReadOnlyDictionary<Guid, DevueltoLinea> Lineas)
{
    /// <summary>Suma lo devuelto por línea de varias devoluciones (y lo que se le pase de antes).</summary>
    public static IReadOnlyDictionary<Guid, DevueltoLinea> Sumar(IEnumerable<DevolucionLocal> devoluciones, IReadOnlyDictionary<Guid, DevueltoLinea>? base_ = null) =>
        devoluciones.SelectMany(d => d.Lineas).Concat(base_ ?? new Dictionary<Guid, DevueltoLinea>())
            .GroupBy(l => l.Key)
            .ToDictionary(g => g.Key, g => new DevueltoLinea(g.Sum(l => l.Value.Cantidad), g.Sum(l => l.Value.Total)));
}
