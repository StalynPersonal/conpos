using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Datos que toda instalación necesita: unidades comunes, listas Detalle/Mayorista y categoría General.</summary>
public interface IDatosBaseService
{
    Task AsegurarAsync(CancellationToken cancellationToken);
}

/// <summary>Catálogos simples: unidades, categorías, marcas y listas de precios. Id vacío = crear.</summary>
public interface ICatalogoService
{
    Task<IReadOnlyList<UnidadDto>> ListarUnidadesAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<UnidadDto> GuardarUnidadAsync(UnidadDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<CategoriaDto>> ListarCategoriasAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<CategoriaDto> GuardarCategoriaAsync(CategoriaDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<MarcaDto>> ListarMarcasAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<MarcaDto> GuardarMarcaAsync(MarcaDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<ListaPrecioDto>> ListarListasPrecioAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<ListaPrecioDto> GuardarListaPrecioAsync(ListaPrecioDto dto, CancellationToken cancellationToken);
}

public interface IProductoService
{
    Task<PaginaDto<ProductoResumenDto>> BuscarAsync(FiltroProductosDto filtro, CancellationToken cancellationToken);
    Task<ProductoDetalleDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<Guid> CrearAsync(GuardarProductoDto dto, CancellationToken cancellationToken);
    Task ActualizarAsync(Guid id, GuardarProductoDto dto, CancellationToken cancellationToken);
    Task CambiarEstadoAsync(Guid id, bool activo, CancellationToken cancellationToken);
    Task<ResultadoPrecioDto> SimularPrecioAsync(SimularPrecioDto dto, CancellationToken cancellationToken);
}
