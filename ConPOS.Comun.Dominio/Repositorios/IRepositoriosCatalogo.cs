using ConPOS.Comun.Dominio.Catalogo;

namespace ConPOS.Comun.Dominio.Repositorios;

public interface IUnidadRepository
{
    Task<IReadOnlyList<Unidad>> ListarAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<Unidad?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> ExisteCodigoAsync(string codigo, Guid? excluirId, CancellationToken cancellationToken);
    void Agregar(Unidad unidad);
}

public interface ICategoriaRepository
{
    Task<IReadOnlyList<Categoria>> ListarAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<Categoria?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(Categoria categoria);
}

public interface IMarcaRepository
{
    Task<IReadOnlyList<Marca>> ListarAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<Marca?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(Marca marca);
}

public interface IFormaPagoRepository
{
    /// <summary>Por tipo y nombre.</summary>
    Task<IReadOnlyList<Ventas.FormaPago>> ListarAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<Ventas.FormaPago?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>True si algún pago, abono o cuadre usa la forma (entonces su tipo ya no cambia).</summary>
    Task<bool> EnUsoAsync(Guid id, CancellationToken cancellationToken);

    void Agregar(Ventas.FormaPago forma);
}

public interface IMotivoDevolucionRepository
{
    Task<IReadOnlyList<MotivoDevolucion>> ListarAsync(bool soloActivos, CancellationToken cancellationToken);
    Task<MotivoDevolucion?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(MotivoDevolucion motivo);
}

public interface IListaPrecioRepository
{
    Task<IReadOnlyList<ListaPrecio>> ListarAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<ListaPrecio?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    Task<ListaPrecio?> ObtenerPredeterminadaAsync(CancellationToken cancellationToken);
    void Agregar(ListaPrecio lista);
}

public sealed record FiltroProductos(string? Texto, Guid? CategoriaId, bool SoloActivos, int Pagina, int TamanoPagina);

public interface IProductoImagenRepository
{
    /// <summary>La imagen del producto si existe (incluye la marcada como quitada, para poder reactivarla). Rastreada.</summary>
    Task<ProductoImagen?> ObtenerPorProductoAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>De los productos dados, cuáles tienen imagen vigente. Consulta liviana (no trae los bytes), para marcar el listado.</summary>
    Task<IReadOnlySet<Guid>> IdsConImagenAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken);

    void Agregar(ProductoImagen imagen);
}

public interface IProductoRepository
{
    Task<(IReadOnlyList<Producto> Elementos, int Total)> BuscarAsync(FiltroProductos filtro, CancellationToken cancellationToken);

    /// <summary>Con sus conversiones y precios vigentes.</summary>
    Task<Producto?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExisteCodigoAsync(string codigo, Guid? excluirProductoId, CancellationToken cancellationToken);

    /// <summary>Id de los productos (no eliminados) con esos códigos.</summary>
    Task<IReadOnlyDictionary<string, Guid>> ObtenerIdsPorCodigoAsync(IReadOnlyCollection<string> codigos, CancellationToken cancellationToken);

    /// <summary>Busca el código de barras en productos y en presentaciones (conversiones).</summary>
    Task<bool> ExisteCodigoBarrasAsync(string codigoBarras, Guid? excluirProductoId, CancellationToken cancellationToken);

    /// <summary>Código y nombre de varios productos (para mostrar en listados de documentos).</summary>
    Task<IReadOnlyDictionary<Guid, (string Codigo, string Nombre)>> ObtenerNombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Tasa de ITBIS de varios productos (p. ej. para estimar el ITBIS de una orden de compra).</summary>
    Task<IReadOnlyDictionary<Guid, TasaItbis>> ObtenerTasasItbisAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    void Agregar(Producto producto);

    /// <summary>Componentes vigentes de los kits indicados (los que no son kits no aparecen).</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ComponenteKit>>> ObtenerComponentesAsync(IReadOnlyCollection<Guid> kitIds, CancellationToken cancellationToken);

    Task<bool> EsKitAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>Si el producto es un servicio (no lleva inventario).</summary>
    Task<bool> EsServicioAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>
    /// True si algo ya se registró en la unidad base del producto: movimientos o existencia, ventas, cotizaciones,
    /// órdenes de compra, conteos, transferencias o es componente de un kit. Con historia, la unidad base no cambia.
    /// </summary>
    Task<bool> TieneMovimientosAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>
    /// Componentes directos de los kits indicados y, bajando, de los kits que contengan (para
    /// <see cref="InventarioKits.Expandir"/>). Los productos que no son kits no aparecen.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>>> ObtenerArbolKitsAsync(
        IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken);
}
