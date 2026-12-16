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

    Task<IReadOnlyList<MotivoDevolucionDto>> ListarMotivosDevolucionAsync(bool soloActivos, CancellationToken cancellationToken);
    Task<MotivoDevolucionDto> GuardarMotivoDevolucionAsync(MotivoDevolucionDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<FormaPagoDto>> ListarFormasPagoAsync(bool soloActivas, CancellationToken cancellationToken);

    /// <summary>Agrega o edita (no se eliminan). Nombre único; efectivo, crédito y nota de crédito, una forma cada uno.</summary>
    Task<FormaPagoDto> GuardarFormaPagoAsync(FormaPagoDto dto, CancellationToken cancellationToken);

    Task<IReadOnlyList<ListaPrecioDto>> ListarListasPrecioAsync(bool soloActivas, CancellationToken cancellationToken);
    Task<ListaPrecioDto> GuardarListaPrecioAsync(ListaPrecioDto dto, CancellationToken cancellationToken);
}

/// <summary>Importación de productos desde Excel (panel > Productos).</summary>
public interface IImportacionProductosService
{
    /// <summary>Libro con los títulos de las columnas (incluye una columna por lista de precios) e instrucciones.</summary>
    Task<ArchivoDto> PlantillaAsync(CancellationToken cancellationToken);

    /// <summary>Revisa el archivo fila por fila; con <paramref name="aplicar"/> guarda las filas sin error.</summary>
    Task<ResultadoImportacionDto> ProcesarAsync(Stream xlsx, bool aplicar, CancellationToken cancellationToken);
}

public interface IProductoService
{
    Task<PaginaDto<ProductoResumenDto>> BuscarAsync(FiltroProductosDto filtro, CancellationToken cancellationToken);
    Task<ProductoDetalleDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<Guid> CrearAsync(GuardarProductoDto dto, CancellationToken cancellationToken);
    Task ActualizarAsync(Guid id, GuardarProductoDto dto, CancellationToken cancellationToken);
    Task CambiarEstadoAsync(Guid id, bool activo, CancellationToken cancellationToken);
    Task<ResultadoPrecioDto> SimularPrecioAsync(SimularPrecioDto dto, CancellationToken cancellationToken);

    /// <summary>Existencia total (todos los almacenes) de un producto, para mostrarla al agregarlo como componente de un kit.</summary>
    Task<decimal> ExistenciaComponenteAsync(Guid productoId, CancellationToken cancellationToken);
}
