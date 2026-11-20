using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Persistencia del punto de venta en SQLite. Cada operación se guarda en una sola transacción.</summary>
public interface IPosLocal
{
    Task<Turno?> ObtenerTurnoAbiertoAsync(CancellationToken cancellationToken);

    Task<Turno?> ObtenerTurnoAsync(Guid turnoId, CancellationToken cancellationToken);

    /// <summary>Guarda el turno nuevo y su operación pendiente. Falla si la caja ya tiene un turno abierto.</summary>
    Task GuardarAperturaAsync(Turno turno, CancellationToken cancellationToken);

    Task GuardarMovimientoCajaAsync(MovimientoCaja movimiento, CancellationToken cancellationToken);

    /// <summary>
    /// En una transacción: toma el siguiente número de venta de la caja, crea la venta con
    /// <paramref name="crear"/>, le asigna el próximo e-NCF de su tipo, registra la salida de inventario
    /// de cada línea y la operación pendiente. Sin e-NCF disponible no se guarda nada.
    /// </summary>
    Task<Venta> GuardarVentaAsync(Func<long, Venta> crear, CancellationToken cancellationToken);

    Task<CuadreTurno> CalcularCuadreAsync(Turno turno, CancellationToken cancellationToken);

    Task<IReadOnlyList<MovimientoCajaDto>> ListarMovimientosCajaAsync(Guid turnoId, CancellationToken cancellationToken);

    /// <summary>Carga el turno, le aplica <paramref name="cerrar"/> y guarda el cierre con su operación pendiente.</summary>
    Task<Turno> CerrarTurnoAsync(Guid turnoId, Action<Turno> cerrar, CancellationToken cancellationToken);

    Task<IReadOnlyList<VentaResumenDto>> ListarVentasAsync(Guid turnoId, CancellationToken cancellationToken);

    Task<Venta?> ObtenerVentaAsync(Guid ventaId, CancellationToken cancellationToken);

    Task<MovimientoCaja?> ObtenerMovimientoCajaAsync(Guid movimientoId, CancellationToken cancellationToken);

    /// <summary>Operaciones que el servidor aún no confirmó (se envían en la fase 7).</summary>
    Task<int> ContarOperacionesPendientesAsync(CancellationToken cancellationToken);
}

public interface IParametrosLocales
{
    Task<ParametrosCajaDto> ObtenerAsync(CancellationToken cancellationToken);
    Task GuardarAsync(ParametrosCajaDto parametros, CancellationToken cancellationToken);
}

/// <summary>Autorización de operaciones sensibles con el PIN de un supervisor (funciona sin conexión).</summary>
public interface IAutorizacionService
{
    /// <summary>Devuelve el usuario del supervisor que autoriza, o el error. Todo intento queda auditado.</summary>
    Task<Resultado<string>> AutorizarAsync(string? pin, string operacion, string? detalle, CancellationToken cancellationToken);
}

public interface ITurnoService
{
    Task<Turno?> ObtenerAbiertoAsync(CancellationToken cancellationToken);

    Task<ResultadoOperacion> AbrirAsync(decimal fondoInicial, CancellationToken cancellationToken);

    /// <summary>Indica si el usuario actual necesita PIN de supervisor para registrar movimientos de caja.</summary>
    bool MovimientoRequiereAutorizacion();

    Task<Resultado<Guid>> RegistrarMovimientoAsync(
        TipoMovimientoCaja tipo, decimal monto, string motivo, string? pinSupervisor, CancellationToken cancellationToken);

    Task<ResumenTurnoDto?> ObtenerResumenAsync(CancellationToken cancellationToken);

    Task<Resultado<Guid>> CerrarAsync(
        IReadOnlyCollection<ConteoDenominacion> conteo, decimal? efectivoContado, string? motivo, string? pinSupervisor,
        CancellationToken cancellationToken);
}

/// <summary>Línea de la venta que el cajero está armando.</summary>
public sealed record LineaEnCurso(
    Guid Id,
    ProductoVentaDto Producto,
    UnidadVentaDto Unidad,
    decimal Cantidad,
    ResultadoPrecio Precio,
    decimal DescuentoPorcentaje,
    string? AutorizadoPor)
{
    public decimal Importe => Precio.Total;
    public decimal Descuento => Montos.Redondear(Importe * DescuentoPorcentaje / 100m);
    public decimal Total => Importe - Descuento;
}

public sealed record TotalesVenta(decimal Subtotal, decimal Descuento, decimal Itbis, decimal Total, decimal Articulos);

/// <summary>Venta en curso (el "carrito"). Es una sola por caja y sobrevive al cambiar de pantalla.</summary>
public interface IVentaEnCurso
{
    IReadOnlyList<LineaEnCurso> Lineas { get; }
    ClienteVenta Cliente { get; }
    TipoComprobanteFiscal TipoComprobante { get; }
    TotalesVenta Totales { get; }
    bool EstaVacia { get; }

    event Action? Cambio;

    /// <summary>Agrega el producto; si ya está con la misma unidad, suma la cantidad y recalcula el escalón de precio.</summary>
    Task<ResultadoOperacion> AgregarAsync(ProductoVentaDto producto, decimal cantidad, Guid unidadId, CancellationToken cancellationToken);

    Task<ResultadoOperacion> CambiarCantidadAsync(Guid lineaId, decimal cantidad, CancellationToken cancellationToken);

    void Quitar(Guid lineaId);

    /// <summary>Aplica el descuento a una línea, o a todas si <paramref name="lineaId"/> es null. Lo valida IPuntoVentaService.</summary>
    void AplicarDescuento(Guid? lineaId, decimal porcentaje, string? autorizadoPor);

    ResultadoOperacion EstablecerCliente(string? nombre, string? documento, TipoComprobanteFiscal tipo);

    void Limpiar();
}

public interface IPuntoVentaService
{
    Task<bool> DescuentoRequiereAutorizacionAsync(decimal porcentaje, CancellationToken cancellationToken);

    Task<ResultadoOperacion> AplicarDescuentoAsync(Guid? lineaId, decimal porcentaje, string? pinSupervisor, CancellationToken cancellationToken);

    /// <summary>Registra la venta en curso con sus pagos y la imprime. La venta queda guardada aunque falle la impresión.</summary>
    Task<Resultado<VentaRegistradaDto>> CobrarAsync(IReadOnlyList<DatosPago> pagos, FormatoImpresion formato, CancellationToken cancellationToken);
}

public interface IServicioImpresion
{
    Task<ResultadoImpresion> ImprimirVentaAsync(Guid ventaId, FormatoImpresion formato, bool esCopia, bool abrirGaveta, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirCierreAsync(Guid turnoId, CancellationToken cancellationToken);

    Task<ResultadoImpresion> ImprimirMovimientoCajaAsync(Guid movimientoId, CancellationToken cancellationToken);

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

/// <summary>Impresión en hoja carta (8½ × 11) y guardado en PDF.</summary>
public interface IImpresoraPaginas
{
    IReadOnlyList<string> ImpresorasInstaladas();

    /// <param name="impresora">null = la impresora predeterminada de Windows.</param>
    Task ImprimirAsync(ContenidoPagina contenido, string? impresora, CancellationToken cancellationToken);

    Task GuardarPdfAsync(ContenidoPagina contenido, string ruta, CancellationToken cancellationToken);
}
