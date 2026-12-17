using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class ProductoService(
    IProductoRepository productos,
    IUnidadRepository unidades,
    ICategoriaRepository categorias,
    IMarcaRepository marcas,
    IListaPrecioRepository listas,
    IInventarioRepository inventario,
    IProductoImagenRepository imagenes,
    IEmpresaRepository empresas,
    IUnidadDeTrabajo unidadDeTrabajo,
    IValidator<GuardarProductoDto> validador) : IProductoService
{
    private const int TamanoMaximoPagina = 200;

    public async Task<PaginaDto<ProductoResumenDto>> BuscarAsync(FiltroProductosDto filtro, CancellationToken cancellationToken)
    {
        var pagina = Math.Max(1, filtro.Pagina);
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, TamanoMaximoPagina);
        var (elementos, total) = await productos.BuscarAsync(
            new FiltroProductos(filtro.Texto?.Trim(), filtro.CategoriaId, filtro.SoloActivos, pagina, tamano), cancellationToken);

        var nombresCategorias = (await categorias.ListarAsync(false, cancellationToken)).ToDictionary(c => c.Id, c => c.Nombre);
        var nombresMarcas = (await marcas.ListarAsync(false, cancellationToken)).ToDictionary(m => m.Id, m => m.Nombre);
        var codigosUnidades = (await unidades.ListarAsync(false, cancellationToken)).ToDictionary(u => u.Id, u => u.Codigo);
        var predeterminada = await listas.ObtenerPredeterminadaAsync(cancellationToken);
        var conImagen = await imagenes.IdsConImagenAsync(elementos.Select(p => p.Id).ToList(), cancellationToken);

        var resumen = elementos.Select(p => new ProductoResumenDto(
            p.Id, p.Codigo, p.CodigoBarras, p.Nombre,
            nombresCategorias.GetValueOrDefault(p.CategoriaId, "—"),
            p.MarcaId is { } marcaId ? nombresMarcas.GetValueOrDefault(marcaId) : null,
            codigosUnidades.GetValueOrDefault(p.UnidadBaseId, "—"),
            p.PreciosVigentes().FirstOrDefault(x => x.ListaPrecioId == predeterminada?.Id && x.CantidadMinima == 0)?.Precio,
            p.TasaItbis, p.Activo, p.ChangeVersion, p.EsKit, conImagen.Contains(p.Id), p.EsServicio)).ToList();

        return new PaginaDto<ProductoResumenDto>(resumen, total, pagina, tamano);
    }

    public async Task<ProductoDetalleDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken)
    {
        var p = await productos.ObtenerPorIdAsync(id, cancellationToken);
        if (p is null)
        {
            return null;
        }

        IReadOnlyList<ComponenteDetalleDto> componentes = [];
        decimal? disponible = null;
        decimal? costo = null;
        if (!p.EsKit)
        {
            // Un servicio no tiene costo de inventario (margen 100 %).
            costo = p.EsServicio ? null : (await inventario.ObtenerCostosPromedioAsync([p.Id], cancellationToken)).TryGetValue(p.Id, out var c) && c > 0 ? c : null;
        }
        else
        {
            var ids = p.ComponentesVigentes().Select(c => c.ComponenteId).ToList();
            var nombres = await productos.ObtenerNombresAsync(ids, cancellationToken);
            var existencias = await inventario.ObtenerCantidadesTotalesAsync(ids, cancellationToken);
            var codigosUnidades = (await unidades.ListarAsync(true, cancellationToken)).ToDictionary(u => u.Id, u => u.Codigo);
            var lista = new List<ComponenteDetalleDto>();
            var servicios = new HashSet<Guid>();
            foreach (var c in p.ComponentesVigentes())
            {
                var componente = await productos.ObtenerPorIdAsync(c.ComponenteId, cancellationToken);
                if (componente?.EsServicio == true)
                {
                    servicios.Add(c.ComponenteId);
                }

                var unidad = componente?.UnidadBaseId;
                lista.Add(new ComponenteDetalleDto(c.ComponenteId, nombres.GetValueOrDefault(c.ComponenteId).Codigo ?? "—",
                    nombres.GetValueOrDefault(c.ComponenteId).Nombre ?? "—",
                    unidad is { } u ? codigosUnidades.GetValueOrDefault(u, "—") : "—", c.Cantidad, existencias.GetValueOrDefault(c.ComponenteId)));
            }

            componentes = lista;
            // Los servicios del kit no llevan inventario: no limitan lo disponible.
            disponible = InventarioKits.Disponible(p.ComponentesVigentes().Where(c => !servicios.Contains(c.ComponenteId))
                .Select(c => (existencias.GetValueOrDefault(c.ComponenteId), c.Cantidad)));

            // Costo del kit: el costo promedio de cada componente por su cantidad.
            var costos = await inventario.ObtenerCostosPromedioAsync(ids, cancellationToken);
            var total = p.ComponentesVigentes().Sum(c => costos.GetValueOrDefault(c.ComponenteId) * c.Cantidad);
            costo = total > 0 ? decimal.Round(total, 4) : null;
        }

        return new ProductoDetalleDto(
            p.Id, p.Codigo, p.CodigoBarras, p.Nombre, p.Descripcion, p.CategoriaId, p.MarcaId, p.UnidadBaseId,
            p.TasaItbis, p.StockMinimo, p.Activo, p.ChangeVersion, p.ModificadoEn ?? p.CreadoEn,
            p.ConversionesVigentes().Select(c => new ConversionDto(c.UnidadId, c.Factor, c.CodigoBarras)).ToList(),
            p.PreciosVigentes().OrderBy(x => x.ListaPrecioId).ThenBy(x => x.CantidadMinima)
                .Select(x => new PrecioDto(x.ListaPrecioId, x.CantidadMinima, x.Precio, x.Etiqueta)).ToList(),
            p.EsKit, componentes, disponible, costo, p.CodigosAlternosVigentes().Select(c => c.Codigo).Order(StringComparer.Ordinal).ToList(),
            await productos.TieneMovimientosAsync(p.Id, cancellationToken),
            p.AcumulaPuntos,
            p.EsServicio);
    }

    public async Task<Guid> CrearAsync(GuardarProductoDto dto, CancellationToken cancellationToken)
    {
        await validador.ValidateAndThrowAsync(dto, cancellationToken);
        await ValidarReferenciasAsync(dto, null, cancellationToken);

        var producto = new Producto(dto.Codigo, dto.CodigoBarras, dto.Nombre, dto.Descripcion, dto.CategoriaId,
            dto.MarcaId, dto.UnidadBaseId, dto.TasaItbis, dto.StockMinimo);
        producto.CambiarAcumulaPuntos(dto.AcumulaPuntos ?? true);
        await AplicarConversionesYPreciosAsync(producto, dto, cancellationToken);
        await AplicarComponentesYServicioAsync(producto, dto, nuevo: true, cancellationToken);

        productos.Agregar(producto);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return producto.Id;
    }

    public async Task ActualizarAsync(Guid id, GuardarProductoDto dto, CancellationToken cancellationToken)
    {
        await validador.ValidateAndThrowAsync(dto, cancellationToken);
        var producto = await productos.ObtenerPorIdAsync(id, cancellationToken) ?? throw new DominioException("El producto no existe.");
        if (dto.UnidadBaseId != producto.UnidadBaseId)
        {
            // Solo para corregir un producto mal creado: con historia, todo está registrado en la unidad vieja.
            if (await productos.TieneMovimientosAsync(id, cancellationToken))
            {
                throw new DominioException(
                    "La unidad base no se puede cambiar: el producto ya tiene movimientos (inventario, ventas o compras) registrados en esa unidad.");
            }

            producto.CambiarUnidadBase(dto.UnidadBaseId);
        }

        await ValidarReferenciasAsync(dto, id, cancellationToken);
        producto.Actualizar(dto.Codigo, dto.CodigoBarras, dto.Nombre, dto.Descripcion, dto.CategoriaId, dto.MarcaId, dto.TasaItbis, dto.StockMinimo);
        if (dto.AcumulaPuntos is { } acumula)
        {
            producto.CambiarAcumulaPuntos(acumula);
        }

        await AplicarConversionesYPreciosAsync(producto, dto, cancellationToken);
        await AplicarComponentesYServicioAsync(producto, dto, nuevo: false, cancellationToken);

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task CambiarEstadoAsync(Guid id, bool activo, CancellationToken cancellationToken)
    {
        var producto = await productos.ObtenerPorIdAsync(id, cancellationToken) ?? throw new DominioException("El producto no existe.");
        producto.CambiarEstado(activo);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<ResultadoPrecioDto> SimularPrecioAsync(SimularPrecioDto dto, CancellationToken cancellationToken)
    {
        var producto = await productos.ObtenerPorIdAsync(dto.ProductoId, cancellationToken) ?? throw new DominioException("El producto no existe.");
        var unidad = await unidades.ObtenerPorIdAsync(dto.UnidadId, cancellationToken) ?? throw new DominioException("La unidad no existe.");
        var todas = await listas.ListarAsync(false, cancellationToken);
        var predeterminada = todas.Single(l => l.EsPredeterminada);

        var incluyeItbis = (await empresas.ObtenerAsync(cancellationToken))?.PrecioIncluyeItbis ?? true;
        var r = CalculadoraPrecio.Calcular(producto, dto.Cantidad, unidad.Id, unidad.PermiteDecimales, predeterminada.Id, dto.ListaClienteId, incluyeItbis);
        return new ResultadoPrecioDto(r.Cantidad, r.CantidadBase, r.PrecioUnidadVendida, r.Total, r.BaseImponible, r.Itbis,
            todas.FirstOrDefault(l => l.Id == r.ListaPrecioId)?.Nombre ?? "—", r.CantidadMinimaAplicada, r.Etiqueta);
    }

    // Un componente de un kit nunca es a su vez un kit, así que su existencia es su total de todos los almacenes.
    public async Task<decimal> ExistenciaComponenteAsync(Guid productoId, CancellationToken cancellationToken) =>
        (await inventario.ObtenerCantidadesTotalesAsync([productoId], cancellationToken)).GetValueOrDefault(productoId);

    private async Task ValidarReferenciasAsync(GuardarProductoDto dto, Guid? productoId, CancellationToken cancellationToken)
    {
        if (await productos.ExisteCodigoAsync(dto.Codigo.Trim().ToUpperInvariant(), productoId, cancellationToken))
        {
            throw new DominioException($"Ya existe un producto con el código '{dto.Codigo.Trim().ToUpperInvariant()}'.");
        }

        var codigosBarras = dto.Conversiones.Select(c => c.CodigoBarras).Append(dto.CodigoBarras).Concat(dto.CodigosAlternos ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).ToList();
        if (codigosBarras.Count != codigosBarras.Distinct().Count())
        {
            throw new DominioException("El mismo código de barras aparece dos veces en el producto.");
        }

        foreach (var codigo in codigosBarras)
        {
            if (await productos.ExisteCodigoBarrasAsync(codigo, productoId, cancellationToken))
            {
                throw new DominioException($"El código de barras '{codigo}' ya pertenece a otro producto.");
            }
        }

        if (await categorias.ObtenerPorIdAsync(dto.CategoriaId, cancellationToken) is null)
        {
            throw new DominioException("La categoría no existe.");
        }

        if (dto.MarcaId is { } marcaId && marcaId != Guid.Empty && await marcas.ObtenerPorIdAsync(marcaId, cancellationToken) is null)
        {
            throw new DominioException("La marca no existe.");
        }

        foreach (var unidadId in dto.Conversiones.Select(c => c.UnidadId).Append(dto.UnidadBaseId).Distinct())
        {
            if (await unidades.ObtenerPorIdAsync(unidadId, cancellationToken) is null)
            {
                throw new DominioException("Una de las unidades no existe.");
            }
        }
    }

    /// <summary>
    /// Kits (fase 16). Reglas: un kit NO puede contener otros kits (se compran y venden sus componentes, no kits dentro
    /// de kits) ni contenerse a sí mismo; sus componentes existen y están activos; y para convertir en kit un producto con
    /// existencia, primero se ajusta a cero (después ya no se puede: un kit no lleva inventario propio).
    /// </summary>
    private async Task AplicarComponentesAsync(Producto producto, GuardarProductoDto dto, bool nuevo, CancellationToken cancellationToken)
    {
        var datos = (dto.Componentes ?? []).Select(c => new DatosComponente(c.ProductoId, c.Cantidad)).ToList();
        if (datos.Count > 0)
        {
            var serviciosEnKit = 0;
            foreach (var dato in datos)
            {
                var componente = await productos.ObtenerPorIdAsync(dato.ComponenteId, cancellationToken)
                    ?? throw new DominioException("Uno de los componentes del kit no existe.");
                if (!componente.Activo)
                {
                    throw new DominioException($"El componente \"{componente.Nombre}\" está inactivo.");
                }

                if (componente.EsKit)
                {
                    throw new DominioException($"El componente \"{componente.Nombre}\" es un kit: un kit no puede contener otros kits.");
                }

                serviciosEnKit += componente.EsServicio ? 1 : 0;
            }

            if (serviciosEnKit == datos.Count)
            {
                throw new DominioException("Un kit necesita al menos un componente que no sea servicio (si todo es servicio, cree un servicio).");
            }

            if (!nuevo && !producto.EsKit
                && (await inventario.ObtenerCantidadesTotalesAsync([producto.Id], cancellationToken)).GetValueOrDefault(producto.Id) != 0)
            {
                throw new DominioException("El producto tiene existencia: ajústela a cero antes de convertirlo en kit (un kit no lleva inventario propio).");
            }
        }

        producto.DefinirComponentes(datos);
    }

    /// <summary>
    /// Servicio (sin inventario) y kit se excluyen. El orden importa: al volverse servicio se quitan antes los componentes;
    /// al dejar de serlo, se desmarca antes de agregarlos. Pasar de bien a servicio (o al revés) solo se permite sin
    /// existencias: si no, el inventario quedaría con unidades de algo que ya no se cuenta.
    /// </summary>
    private async Task AplicarComponentesYServicioAsync(Producto producto, GuardarProductoDto dto, bool nuevo, CancellationToken cancellationToken)
    {
        var esServicio = dto.EsServicio ?? producto.EsServicio;
        if (!nuevo && esServicio != producto.EsServicio
            && (await inventario.ObtenerCantidadesTotalesAsync([producto.Id], cancellationToken)).GetValueOrDefault(producto.Id) != 0)
        {
            throw new DominioException(esServicio
                ? "El producto tiene existencias: ajústelas a cero antes de convertirlo en servicio (un servicio no lleva inventario)."
                : "El servicio tiene existencias registradas: ajústelas a cero antes de convertirlo en producto con inventario.");
        }

        if (esServicio)
        {
            await AplicarComponentesAsync(producto, dto, nuevo, cancellationToken);
            producto.CambiarEsServicio(true);
        }
        else
        {
            producto.CambiarEsServicio(false);
            await AplicarComponentesAsync(producto, dto, nuevo, cancellationToken);
        }
    }

    private async Task AplicarConversionesYPreciosAsync(Producto producto, GuardarProductoDto dto, CancellationToken cancellationToken)
    {
        var predeterminada = await listas.ObtenerPredeterminadaAsync(cancellationToken)
            ?? throw new DominioException("No existe la lista de precios predeterminada.");

        foreach (var listaId in dto.Precios.Select(p => p.ListaPrecioId).Distinct())
        {
            if (await listas.ObtenerPorIdAsync(listaId, cancellationToken) is null)
            {
                throw new DominioException("Una de las listas de precios no existe.");
            }
        }

        producto.ReemplazarConversiones(dto.Conversiones.Select(c => new DatosConversion(c.UnidadId, c.Factor, c.CodigoBarras)).ToList());
        if (dto.CodigosAlternos is not null)   // null = no tocarlos (p. ej. una importación sin esa columna)
        {
            producto.ReemplazarCodigosAlternos(dto.CodigosAlternos);
        }

        producto.ReemplazarPrecios(
            dto.Precios.Select(p => new DatosPrecio(p.ListaPrecioId, p.CantidadMinima, p.Precio, p.Etiqueta)).ToList(),
            predeterminada.Id);
    }
}
