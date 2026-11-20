using ConPOS.Comun.Dominio.Inventario;

namespace ConPOS.Servidor.Aplicacion.Dtos;

public sealed record AlmacenDto(Guid Id, string Nombre, Guid SucursalId, string Sucursal, bool EsPrincipal);

public sealed record FiltroExistenciasDto(
    string? Texto = null, Guid? AlmacenId = null, bool SoloBajoMinimo = false, bool SoloNegativas = false, int Pagina = 1, int TamanoPagina = 25);

public sealed record ExistenciaDto(
    Guid ProductoId,
    string Codigo,
    string Producto,
    string Unidad,
    Guid AlmacenId,
    string Almacen,
    decimal Cantidad,
    decimal StockMinimo,
    decimal CostoPromedio,
    decimal Valor)
{
    public bool Negativa => Cantidad < 0;
    public bool BajoMinimo => Cantidad >= 0 && Cantidad <= StockMinimo && StockMinimo > 0;
}

public sealed record MovimientoDto(
    Guid Id,
    DateTimeOffset Fecha,
    TipoMovimiento Tipo,
    string TipoNombre,
    string Almacen,
    string Referencia,
    decimal CantidadConSigno,
    decimal CostoUnitario,
    decimal SaldoDespues,
    decimal CostoPromedioDespues,
    string? Usuario,
    string? Motivo);

/// <summary>Movimiento que llega de otro módulo (compras, ventas sincronizadas). Id del origen = idempotente.</summary>
public sealed record RegistrarMovimientoDto(
    Guid Id,
    Guid ProductoId,
    Guid AlmacenId,
    TipoMovimiento Tipo,
    decimal Cantidad,
    decimal? CostoUnitario,
    string Referencia,
    string? Motivo,
    DateTimeOffset Fecha,
    Guid? TerminalId = null);

/// <param name="Aplicado">false si el movimiento ya se había registrado antes (reenvío).</param>
public sealed record ResultadoMovimientoDto(bool Aplicado, decimal Saldo, decimal CostoPromedio);

/// <param name="Diferencia">Positiva = entrada, negativa = salida (en unidad base).</param>
public sealed record AjusteInventarioDto(Guid ProductoId, Guid AlmacenId, decimal Diferencia, decimal? CostoUnitario, string Motivo);

public sealed record AlertasInventarioDto(int BajoMinimo, int Negativas);

public sealed record CrearConteoDto(Guid AlmacenId, string Descripcion, Guid? CategoriaId, IReadOnlyList<Guid>? ProductoIds);

public sealed record LineaConteoDto(Guid ProductoId, string Codigo, string Producto, decimal CantidadSistema, decimal? CantidadContada, decimal? DiferenciaAplicada);

public sealed record ConteoDto(
    Guid Id, int Numero, Guid AlmacenId, string Almacen, string Descripcion, EstadoConteo Estado,
    DateTimeOffset CreadoEn, DateTimeOffset? AplicadoEn, string? Motivo, IReadOnlyList<LineaConteoDto> Lineas)
{
    public int Contadas => Lineas.Count(l => l.CantidadContada is not null);
}

public sealed record LineaTransferenciaDto(Guid ProductoId, string Codigo, string Producto, decimal CantidadEnviada, decimal? CantidadRecibida, decimal CostoUnitario)
{
    public decimal Diferencia => (CantidadRecibida ?? CantidadEnviada) - CantidadEnviada;
}

public sealed record TransferenciaDto(
    Guid Id, int Numero, string Origen, string Destino, EstadoTransferencia Estado,
    DateTimeOffset EnviadaEn, DateTimeOffset? RecibidaEn, IReadOnlyList<LineaTransferenciaDto> Lineas);

public sealed record CrearTransferenciaDto(Guid AlmacenOrigenId, Guid AlmacenDestinoId, IReadOnlyList<(Guid ProductoId, decimal Cantidad)> Lineas);
