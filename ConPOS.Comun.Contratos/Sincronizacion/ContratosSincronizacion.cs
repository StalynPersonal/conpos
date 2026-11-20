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
    MovimientoCajaSync? MovimientoCaja = null);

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
    string? ENcf = null);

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
    string? AutorizadoPor);

public sealed record PagoVentaSync(int Metodo, decimal Monto, string? Referencia);

/// <summary>El turno completo. En "TurnoCerrado" vienen además los datos del cierre.</summary>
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
    decimal? EfectivoContado,
    decimal? TotalVendido,
    string? MotivoDiferencia,
    string? AutorizadoPor,
    IReadOnlyList<DenominacionSync> Denominaciones);

public sealed record DenominacionSync(decimal Valor, int Cantidad);

public sealed record MovimientoCajaSync(
    Guid Id,
    Guid TurnoId,
    int Tipo,
    decimal Monto,
    string Motivo,
    string Usuario,
    string? AutorizadoPor,
    DateTimeOffset Fecha);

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

public sealed record CategoriaSync(Guid Id, string Nombre, bool Activa, long ChangeVersion, bool Eliminado);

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
    bool Eliminado);

public sealed record ConversionSync(Guid Id, Guid ProductoId, Guid UnidadId, decimal Factor, string? CodigoBarras, long ChangeVersion, bool Eliminado);

public sealed record PrecioSync(
    Guid Id, Guid ProductoId, Guid ListaPrecioId, decimal CantidadMinima, decimal Precio, string? Etiqueta, long ChangeVersion, bool Eliminado);

/// <summary>Existencia confirmada del almacén de la caja.</summary>
public sealed record ExistenciaSync(Guid ProductoId, Guid AlmacenId, decimal Cantidad, long ChangeVersion);
