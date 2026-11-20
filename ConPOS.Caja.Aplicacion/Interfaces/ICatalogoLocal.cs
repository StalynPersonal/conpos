using ConPOS.Comun.Dominio.Catalogo;

namespace ConPOS.Caja.Aplicacion.Interfaces;

public sealed record ProductoEncontradoDto(
    Guid Id,
    string Codigo,
    string? CodigoBarras,
    string Nombre,
    string UnidadBase,
    decimal? PrecioDetalle,
    decimal? ExistenciaEstimada);

public sealed record UnidadVentaDto(Guid UnidadId, string Codigo, string Nombre, decimal Factor, bool PermiteDecimales, string? CodigoBarras);

/// <param name="UnidadSugeridaId">La unidad del código escaneado (ej. el código de la CAJA sugiere vender por caja).</param>
public sealed record ProductoVentaDto(
    Guid Id,
    string Codigo,
    string Nombre,
    TasaItbis TasaItbis,
    IReadOnlyList<UnidadVentaDto> Unidades,
    Guid UnidadSugeridaId);

/// <summary>Catálogo de la caja (copia local en SQLite): funciona sin conexión.</summary>
public interface ICatalogoLocal
{
    /// <summary>Busca productos activos por nombre o código (parcial) o por código de barras (exacto).</summary>
    Task<IReadOnlyList<ProductoEncontradoDto>> BuscarAsync(string texto, int maximo, CancellationToken cancellationToken);

    /// <summary>Lo que escanea o escribe el cajero: código del producto, su código de barras o el de una presentación.</summary>
    Task<ProductoVentaDto?> ObtenerParaVentaAsync(string codigo, CancellationToken cancellationToken);

    /// <summary>Precio con la misma regla que el servidor (CalculadoraPrecio).</summary>
    Task<ResultadoPrecio> CalcularPrecioAsync(Guid productoId, decimal cantidad, Guid unidadId, Guid? listaClienteId, CancellationToken cancellationToken);
}
