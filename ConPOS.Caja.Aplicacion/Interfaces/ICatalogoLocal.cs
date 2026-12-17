using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Promociones;

namespace ConPOS.Caja.Aplicacion.Interfaces;

public sealed record ProductoEncontradoDto(
    Guid Id,
    string Codigo,
    string? CodigoBarras,
    string Nombre,
    string UnidadBase,
    decimal? PrecioDetalle,
    decimal? ExistenciaEstimada,
    bool EsKit = false,
    IReadOnlyList<UnidadVentaDto>? Unidades = null,
    Guid UnidadSugeridaId = default,
    bool EsServicio = false);

public sealed record UnidadVentaDto(Guid UnidadId, string Codigo, string Nombre, decimal Factor, bool PermiteDecimales, string? CodigoBarras);

/// <summary>Categoría replicada en la caja, para filtrar la cuadrícula táctil.</summary>
public sealed record CategoriaCajaDto(Guid Id, string Nombre);

/// <summary>Un producto como mosaico de la pantalla táctil: nombre, precio e imagen (data URL) si tiene.</summary>
/// <param name="PrecioDetalle">Precio de la lista del cliente si la tiene para el producto; si no, el de la lista Detalle.</param>
/// <param name="DeListaCliente">El precio mostrado es el de la lista del cliente (no el de Detalle).</param>
public sealed record ProductoTactilDto(Guid Id, string Codigo, string Nombre, decimal? PrecioDetalle, string? ImagenUrl, bool DeListaCliente = false);

/// <summary>Lista de precios conocida por la caja (para el aviso de la lista del cliente en el POS).</summary>
public sealed record ListaPrecioCajaDto(Guid Id, string Nombre, bool EsPredeterminada);

/// <param name="UnidadSugeridaId">La unidad del código escaneado (ej. el código de la CAJA sugiere vender por caja).</param>
public sealed record ProductoVentaDto(
    Guid Id,
    string Codigo,
    string Nombre,
    TasaItbis TasaItbis,
    IReadOnlyList<UnidadVentaDto> Unidades,
    Guid UnidadSugeridaId,
    Guid CategoriaId = default,
    Guid? MarcaId = null,
    bool EsServicio = false);

/// <summary>Promociones activas replicadas en la caja y el contexto para evaluarlas (fase 15).</summary>
/// <param name="PrecioIncluyeItbis">Si la empresa factura con el ITBIS incluido; si no, los precios de oferta van sin ITBIS.</param>
public sealed record PromocionesCajaDto(
    IReadOnlyList<Promocion> Promociones, Guid ListaPredeterminadaId, Guid? SucursalId, bool PrecioIncluyeItbis = true)
{
    public static readonly PromocionesCajaDto Ninguna = new([], Guid.Empty, null);
}

/// <summary>Catálogo de la caja (copia local en SQLite): funciona sin conexión.</summary>
public interface ICatalogoLocal
{
    /// <summary>Por debajo de esta cantidad de caracteres (sin espacios) solo se busca el código exacto, no la descripción.</summary>
    const int MinimoCaracteresDescripcion = 3;

    /// <summary>
    /// Busca productos activos por código de barras (exacto) o, si no hay, por palabras: cada una debe estar en el nombre
    /// (sin tildes) o en el código, en cualquier orden. Con menos de <see cref="MinimoCaracteresDescripcion"/> caracteres
    /// solo devuelve el producto con ese código exacto.
    /// </summary>
    Task<IReadOnlyList<ProductoEncontradoDto>> BuscarAsync(string texto, int maximo, CancellationToken cancellationToken);

    /// <summary>Lo que escanea o escribe el cajero: código del producto, su código de barras o el de una presentación.</summary>
    Task<ProductoVentaDto?> ObtenerParaVentaAsync(string codigo, CancellationToken cancellationToken);

    /// <summary>Categorías activas, para los filtros de la pantalla táctil.</summary>
    Task<IReadOnlyList<CategoriaCajaDto>> ListarCategoriasAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Productos para la cuadrícula táctil: activos, filtrados por categoría o texto, con su imagen. Limitado a
    /// <paramref name="maximo"/> para no cargar miles de imágenes.
    /// </summary>
    /// <param name="listaClienteId">Lista del cliente de la venta: su precio reemplaza al de Detalle en los productos que lo tengan.</param>
    Task<IReadOnlyList<ProductoTactilDto>> ListarParaTactilAsync(
        string? texto, Guid? categoriaId, int maximo, CancellationToken cancellationToken, Guid? listaClienteId = null);

    Task<IReadOnlyList<ListaPrecioCajaDto>> ListarListasPrecioAsync(CancellationToken cancellationToken);

    /// <summary>Precio con la misma regla que el servidor (CalculadoraPrecio).</summary>
    Task<ResultadoPrecio> CalcularPrecioAsync(Guid productoId, decimal cantidad, Guid unidadId, Guid? listaClienteId, CancellationToken cancellationToken);

    /// <summary>Promociones activas (las vigentes las decide el motor según la hora de la venta).</summary>
    Task<PromocionesCajaDto> ObtenerPromocionesAsync(CancellationToken cancellationToken);

    /// <summary>De estos productos, los que no dan puntos de fidelidad (por el producto o por su categoría).</summary>
    Task<IReadOnlySet<Guid>> ProductosSinPuntosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken);

    /// <summary>Motivos de devolución activos (catálogo del panel), para el desplegable de Devoluciones.</summary>
    Task<IReadOnlyList<string>> ListarMotivosDevolucionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Formas de pago del catálogo del panel, por tipo y nombre. Si la caja todavía no lo sincronizó, las seis base.
    /// </summary>
    Task<IReadOnlyList<FormaPagoCajaDto>> ListarFormasPagoAsync(bool soloActivas, CancellationToken cancellationToken);
}

/// <summary>Forma de pago del catálogo: el <paramref name="Tipo"/> decide el comportamiento al cobrar.</summary>
public sealed record FormaPagoCajaDto(Guid Id, string Nombre, Comun.Dominio.Ventas.MetodoPago Tipo, bool Activa = true);
