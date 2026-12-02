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

    void Agregar(Producto producto);

    /// <summary>Componentes vigentes de los kits indicados (los que no son kits no aparecen).</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ComponenteKit>>> ObtenerComponentesAsync(IReadOnlyCollection<Guid> kitIds, CancellationToken cancellationToken);

    Task<bool> EsKitAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>
    /// Componentes directos de los kits indicados y, bajando, de los kits que contengan (para
    /// <see cref="InventarioKits.Expandir"/>). Los productos que no son kits no aparecen.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>>> ObtenerArbolKitsAsync(
        IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken);

    /// <summary>Nombre de un kit vigente que usa el producto como componente, o null.</summary>
    Task<string?> KitQueLoUsaAsync(Guid productoId, CancellationToken cancellationToken);

    /// <summary>Kits vigentes que contienen al producto, directamente o dentro de otro kit (id y nombre).</summary>
    Task<IReadOnlyList<(Guid Id, string Nombre)>> ObtenerKitsQueLoUsanAsync(Guid productoId, CancellationToken cancellationToken);
}
