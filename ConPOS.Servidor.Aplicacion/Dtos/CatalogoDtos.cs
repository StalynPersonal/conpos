using ConPOS.Comun.Dominio.Catalogo;

namespace ConPOS.Servidor.Aplicacion.Dtos;

public sealed record UnidadDto(Guid Id, string Codigo, string Nombre, bool PermiteDecimales, bool Activa);

/// <param name="AcumulaPuntos">Si sus productos dan puntos de fidelidad (null al guardar = no cambia).</param>
public sealed record CategoriaDto(Guid Id, string Nombre, bool Activa, bool? AcumulaPuntos = null);

public sealed record MarcaDto(Guid Id, string Nombre, bool Activa);

public sealed record MotivoDevolucionDto(Guid Id, string Nombre, bool Activo);

/// <param name="EsBase">Una de las seis formas iniciales: su tipo no cambia.</param>
/// <param name="EnUso">Tiene pagos, abonos o cuadres: su tipo ya no cambia.</param>
public sealed record FormaPagoDto(Guid Id, string Nombre, Comun.Dominio.Ventas.MetodoPago Tipo, bool Activa, bool EsBase = false, bool EnUso = false);

public sealed record ListaPrecioDto(Guid Id, string Nombre, bool EsPredeterminada, bool Activa);

public sealed record PaginaDto<T>(IReadOnlyList<T> Elementos, int Total, int Pagina, int TamanoPagina)
{
    public int TotalPaginas => TamanoPagina <= 0 ? 0 : (int)Math.Ceiling(Total / (double)TamanoPagina);
}

public sealed record FiltroProductosDto(string? Texto = null, Guid? CategoriaId = null, bool SoloActivos = false, int Pagina = 1, int TamanoPagina = 25);

public sealed record ProductoResumenDto(
    Guid Id,
    string Codigo,
    string? CodigoBarras,
    string Nombre,
    string Categoria,
    string? Marca,
    string Unidad,
    decimal? PrecioDetalle,
    TasaItbis TasaItbis,
    bool Activo,
    long ChangeVersion,
    bool EsKit = false,
    bool TieneImagen = false,
    bool EsServicio = false);

public sealed record ConversionDto(Guid UnidadId, decimal Factor, string? CodigoBarras);

public sealed record PrecioDto(Guid ListaPrecioId, decimal CantidadMinima, decimal Precio, string? Etiqueta);

/// <param name="Cantidad">Unidades base del componente por cada unidad del kit.</param>
public sealed record ComponenteDto(Guid ProductoId, decimal Cantidad);

/// <param name="Existencia">Existencia del componente sumando todos los almacenes.</param>
public sealed record ComponenteDetalleDto(Guid ProductoId, string Codigo, string Nombre, string Unidad, decimal Cantidad, decimal Existencia);

/// <summary>Datos completos para crear o actualizar un producto (datos, conversiones y precios en una sola operación).</summary>
public sealed record GuardarProductoDto(
    string Codigo,
    string? CodigoBarras,
    string Nombre,
    string? Descripcion,
    Guid CategoriaId,
    Guid? MarcaId,
    Guid UnidadBaseId,
    TasaItbis TasaItbis,
    decimal StockMinimo,
    IReadOnlyList<ConversionDto> Conversiones,
    IReadOnlyList<PrecioDto> Precios,
    IReadOnlyList<ComponenteDto>? Componentes = null,
    IReadOnlyList<string>? CodigosAlternos = null,
    bool? AcumulaPuntos = null,   // null = no cambia (al crear: acumula)
    bool? EsServicio = null);     // null = no cambia (al crear: bien)

public sealed record ProductoDetalleDto(
    Guid Id,
    string Codigo,
    string? CodigoBarras,
    string Nombre,
    string? Descripcion,
    Guid CategoriaId,
    Guid? MarcaId,
    Guid UnidadBaseId,
    TasaItbis TasaItbis,
    decimal StockMinimo,
    bool Activo,
    long ChangeVersion,
    DateTimeOffset? ModificadoEn,
    IReadOnlyList<ConversionDto> Conversiones,
    IReadOnlyList<PrecioDto> Precios,
    bool EsKit = false,
    IReadOnlyList<ComponenteDetalleDto>? Componentes = null,
    decimal? DisponibleKit = null,
    decimal? CostoPromedio = null,
    IReadOnlyList<string>? CodigosAlternos = null,
    bool TieneMovimientos = false,
    bool AcumulaPuntos = true,
    bool EsServicio = false);

public static class AccionImportacion
{
    public const string Nuevo = "Nuevo";
    public const string Actualizar = "Actualizar";
    public const string Error = "Error";
}

/// <param name="Fila">Número de la fila en Excel.</param>
public sealed record FilaImportacionDto(int Fila, string Codigo, string Nombre, string Accion, string? Error);

/// <param name="Aplicado">False: solo se revisó (vista previa); nada se guardó.</param>
public sealed record ResultadoImportacionDto(
    bool Aplicado, int Nuevos, int Actualizados, int ConError, IReadOnlyList<FilaImportacionDto> Filas, IReadOnlyList<string> Avisos);

public sealed record SimularPrecioDto(Guid ProductoId, decimal Cantidad, Guid UnidadId, Guid? ListaClienteId);

public sealed record ResultadoPrecioDto(
    decimal Cantidad,
    decimal CantidadBase,
    decimal PrecioUnidadVendida,
    decimal Total,
    decimal BaseImponible,
    decimal Itbis,
    string Lista,
    decimal CantidadMinimaAplicada,
    string? Etiqueta);
