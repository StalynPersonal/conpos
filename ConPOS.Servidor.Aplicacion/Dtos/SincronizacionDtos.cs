using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Servidor.Aplicacion.Dtos;

/// <summary>Operación recibida de una caja (outbox). Según el tipo trae la venta, el turno o el movimiento.</summary>
public sealed record OperacionEntranteDto(
    Guid Id,
    long Secuencia,
    string Tipo,
    DateTimeOffset Fecha,
    VentaEntranteDto? Venta,
    TurnoEntranteDto? Turno,
    MovimientoCajaEntranteDto? MovimientoCaja,
    AbonoEntranteDto? Abono = null,
    CotizacionEntranteDto? Cotizacion = null,
    DevolucionEntranteDto? Devolucion = null,
    ConduceEntranteDto? Conduce = null,
    AnulacionCotizacionEntranteDto? AnulacionCotizacion = null,
    ClienteNuevoEntranteDto? ClienteNuevo = null);

public sealed record ClienteNuevoEntranteDto(
    Guid Id, string Nombre, string? Documento, string? Telefono, string? Correo, string? Direccion, TipoComprobanteFiscal TipoComprobante);

public sealed record AnulacionCotizacionEntranteDto(Guid CotizacionId, string Usuario, string Motivo, DateTimeOffset Fecha);

public sealed record VentaEntranteDto(
    Guid Id,
    Guid TurnoId,
    long Numero,
    DateTimeOffset Fecha,
    Guid UsuarioId,
    string Usuario,
    ClienteVenta Cliente,
    TipoComprobanteFiscal TipoComprobante,
    IReadOnlyList<DatosLineaVenta> Lineas,
    IReadOnlyList<DatosPago> Pagos,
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

public sealed record TurnoEntranteDto(
    Guid Id,
    Guid UsuarioId,
    string Usuario,
    string NombreUsuario,
    decimal FondoInicial,
    DateTimeOffset AbiertoEn,
    CierreEntranteDto? Cierre,
    long Numero = 0,
    string? CodigoCaja = null);

public sealed record CierreEntranteDto(
    DateTimeOffset CerradoEn,
    string CerradoPor,
    decimal EfectivoEsperado,
    decimal TotalVendido,
    IReadOnlyList<ConteoDenominacion> Conteo,
    IReadOnlyList<DeclaracionCuadre> Metodos);

public sealed record MovimientoCajaEntranteDto(
    Guid Id, Guid TurnoId, TipoMovimientoCaja Tipo, decimal Monto, string Motivo, string Usuario, string? AutorizadoPor, DateTimeOffset Fecha,
    Guid? SuplidorId = null);

public static class EstadosOperacion
{
    public const string Procesada = "Procesada";
    public const string YaRecibida = "YaRecibida";
    public const string Rechazada = "Rechazada";
}

public sealed record ResultadoOperacionDto(Guid Id, string Estado, string? Error);

public sealed record LatidoDto(
    string VersionApp, int OperacionesPendientes, DateTimeOffset HoraCaja, long? DiscoLibreMb,
    IReadOnlyList<ConsumoSecuenciaDto>? Secuencias = null);

// ---------- Panel ----------

public sealed record VentasPorCajaDto(int NumeroCaja, int Cantidad, decimal Total);

/// <param name="ErrorTecnico">Apartada por un error técnico: se puede reprocesar.</param>
public sealed record OperacionRechazadaDto(
    Guid Id, int NumeroCaja, long Secuencia, string Tipo, DateTimeOffset Fecha, DateTimeOffset RecibidaEn, string? Error, bool ErrorTecnico,
    bool Reprocesada);

public sealed record VentasDiaDto(DateOnly Dia, int Cantidad, decimal Total);

public sealed record ResumenVentasDto(int Cantidad, decimal Total, IReadOnlyList<VentasPorCajaDto> PorCaja);

public sealed record VentaRecibidaDto(
    Guid Id, string Numero, int NumeroCaja, DateTimeOffset Fecha, string Usuario, string Cliente,
    TipoComprobanteFiscal TipoComprobante, string? ENcf, decimal Total, string FormasPago, string Caja = "", Guid? SucursalId = null);
