using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Promociones;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class CatalogoLocal(IDbContextFactory<CajaDbContext> fabrica) : ICatalogoLocal
{
    public async Task<IReadOnlySet<Guid>> ProductosSinPuntosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken)
    {
        if (productoIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var categoriasSin = db.Categorias.Where(c => !c.AcumulaPuntos).Select(c => c.Id);
        var ids = await db.Productos.AsNoTracking()
            .Where(p => productoIds.Contains(p.Id) && (!p.AcumulaPuntos || categoriasSin.Contains(p.CategoriaId)))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public async Task<IReadOnlyList<ProductoEncontradoDto>> BuscarAsync(string texto, int maximo, CancellationToken cancellationToken)
    {
        var limpio = (texto ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            return [];
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var listaDetalle = await ListaPredeterminadaAsync(db, cancellationToken);
        var activos = db.Productos.AsNoTracking().Where(p => p.Activo && !p.Eliminado);

        // Código de barras exacto (lo que manda el lector), por índice: si existe, es la respuesta.
        // Así un escaneo no recorre los 50,000 productos (requisito: búsqueda < 200 ms).
        var porConversion = db.ConversionesUnidad.Where(c => c.CodigoBarras == limpio && !c.Eliminado).Select(c => c.ProductoId);
        var porAlterno = db.CodigosBarrasAlternos.Where(c => c.Codigo == limpio && !c.Eliminado).Select(c => c.ProductoId);
        var exactos = activos.Where(p => p.CodigoBarras == limpio || porConversion.Contains(p.Id) || porAlterno.Contains(p.Id));
        // Con menos de 3 caracteres no se busca por descripción (traería casi todo): solo el código exacto (ej. "M1").
        var corto = limpio.Replace(" ", "").Length < ICatalogoLocal.MinimoCaracteresDescripcion;
        var codigo = limpio.ToUpperInvariant();
        var consulta = await exactos.AnyAsync(cancellationToken) ? exactos
            : corto ? activos.Where(p => p.Codigo == codigo)
            : PorPalabras(activos, limpio);

        // Se ordena por una expresión (Nombre || '') a propósito: con "ORDER BY Nombre ... LIMIT" SQLite recorre el índice de
        // Nombre y va a la tabla fila por fila para evaluar el LIKE (≈90 ms con 50,000 productos). Así recorre la tabla una
        // vez y ordena solo lo que coincide (≈10 ms).
        var productos = await consulta
            .Include(p => p.Precios.Where(x => !x.Eliminado && x.ListaPrecioId == listaDetalle && x.CantidadMinima == 0))
            .OrderBy(p => p.Nombre + "")
            .Take(Math.Clamp(maximo, 1, 100))
            .ToListAsync(cancellationToken);

        var unidades = await db.Unidades.AsNoTracking().ToDictionaryAsync(u => u.Id, cancellationToken);

        // Las conversiones (presentaciones) solo de los productos encontrados: una consulta liviana, sin tocar el recorrido
        // pesado de arriba (requisito: búsqueda < 200 ms con 50,000 productos).
        var ids = productos.Select(p => p.Id).ToList();
        var conversiones = (await db.ConversionesUnidad.AsNoTracking()
                .Where(c => ids.Contains(c.ProductoId) && !c.Eliminado).ToListAsync(cancellationToken))
            .GroupBy(c => c.ProductoId)
            .ToDictionary(g => g.Key, g => (IEnumerable<ConversionUnidad>)g.ToList());

        // Existencia estimada (solo si la caja ya está registrada y sabe de qué almacén vende).
        var almacenId = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => (Guid?)c.AlmacenId).FirstOrDefaultAsync(cancellationToken);
        var existencias = almacenId is { } almacen
            ? await InventarioLocal.CalcularAsync(db, almacen, productos.Select(p => p.Id).ToList(), cancellationToken)
            : [];

        return productos.Select(p => new ProductoEncontradoDto(
            p.Id, p.Codigo, p.CodigoBarras, p.Nombre, unidades.GetValueOrDefault(p.UnidadBaseId)?.Codigo ?? "—",
            p.Precios.FirstOrDefault()?.Precio,
            existencias.TryGetValue(p.Id, out var existencia) && !p.EsServicio ? existencia.CantidadEstimada : null, p.EsKit,
            ArmarUnidadesVenta(p, conversiones.GetValueOrDefault(p.Id, []), unidades), p.UnidadBaseId, p.EsServicio)).ToList();
    }

    /// <summary>
    /// Cada palabra debe aparecer en el nombre (sin acentos) o en el código, en cualquier orden:
    /// "cable 12" encuentra "Cable THHN #12" aunque las palabras no vayan juntas.
    /// </summary>
    private static IQueryable<Producto> PorPalabras(IQueryable<Producto> productos, string texto)
    {
        foreach (var palabra in texto.Replace("%", "").Replace("_", "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var patron = $"%{palabra}%";
            var patronPlano = FuncionesSqlite.Plano(patron);
            productos = productos.Where(p => EF.Functions.Like(FuncionesSqlite.Plano(p.Nombre), patronPlano) || EF.Functions.Like(p.Codigo, patron));
        }

        return productos;
    }

    public async Task<ProductoVentaDto?> ObtenerParaVentaAsync(string codigo, CancellationToken cancellationToken)
    {
        var limpio = (codigo ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            return null;
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var codigoProducto = limpio.ToUpperInvariant();

        var producto = await CargarProducto(db)
            .FirstOrDefaultAsync(p => p.Activo && !p.Eliminado && (p.Codigo == codigoProducto || p.CodigoBarras == limpio), cancellationToken);
        var unidadSugerida = producto?.UnidadBaseId;

        if (producto is null)
        {
            // Código alterno: la misma unidad base del producto.
            var alterno = await db.CodigosBarrasAlternos.AsNoTracking()
                .Where(c => c.Codigo == limpio && !c.Eliminado).Select(c => (Guid?)c.ProductoId).FirstOrDefaultAsync(cancellationToken);
            if (alterno is { } productoAlterno)
            {
                producto = await CargarProducto(db).FirstOrDefaultAsync(p => p.Id == productoAlterno && p.Activo && !p.Eliminado, cancellationToken);
                unidadSugerida = producto?.UnidadBaseId;
            }
        }

        if (producto is null)
        {
            var conversion = await db.ConversionesUnidad.AsNoTracking()
                .FirstOrDefaultAsync(c => c.CodigoBarras == limpio && !c.Eliminado, cancellationToken);
            if (conversion is null)
            {
                return null;
            }

            producto = await CargarProducto(db).FirstOrDefaultAsync(p => p.Id == conversion.ProductoId && p.Activo && !p.Eliminado, cancellationToken);
            unidadSugerida = conversion.UnidadId;
        }

        if (producto is null)
        {
            return null;
        }

        var unidades = await db.Unidades.AsNoTracking().ToDictionaryAsync(u => u.Id, cancellationToken);
        return new ProductoVentaDto(producto.Id, producto.Codigo, producto.Nombre, producto.TasaItbis,
            ArmarUnidadesVenta(producto, producto.ConversionesVigentes(), unidades), unidadSugerida!.Value, producto.CategoriaId, producto.MarcaId,
            producto.EsServicio);
    }

    /// <summary>Unidades vendibles de un producto: la base (factor 1) más sus conversiones (presentaciones).</summary>
    private static IReadOnlyList<UnidadVentaDto> ArmarUnidadesVenta(Producto producto, IEnumerable<ConversionUnidad> conversiones, IReadOnlyDictionary<Guid, Unidad> unidades)
    {
        var lista = new List<UnidadVentaDto>();
        if (unidades.TryGetValue(producto.UnidadBaseId, out var unidadBase))
        {
            lista.Add(new UnidadVentaDto(unidadBase.Id, unidadBase.Codigo, unidadBase.Nombre, 1m, unidadBase.PermiteDecimales, producto.CodigoBarras));
        }

        lista.AddRange(conversiones
            .Where(c => !c.Eliminado && unidades.ContainsKey(c.UnidadId))
            .Select(c => new UnidadVentaDto(c.UnidadId, unidades[c.UnidadId].Codigo, unidades[c.UnidadId].Nombre, c.Factor,
                unidades[c.UnidadId].PermiteDecimales, c.CodigoBarras)));

        return lista;
    }

    public async Task<IReadOnlyList<CategoriaCajaDto>> ListarCategoriasAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Categorias.AsNoTracking().Where(c => c.Activa && !c.Eliminado)
            .OrderBy(c => c.Nombre).Select(c => new CategoriaCajaDto(c.Id, c.Nombre)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ListaPrecioCajaDto>> ListarListasPrecioAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.ListasPrecio.AsNoTracking().Where(l => !l.Eliminado)
            .Select(l => new ListaPrecioCajaDto(l.Id, l.Nombre, l.EsPredeterminada)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ProductoTactilDto>> ListarParaTactilAsync(
        string? texto, Guid? categoriaId, int maximo, CancellationToken cancellationToken, Guid? listaClienteId = null)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var listaDetalle = await ListaPredeterminadaAsync(db, cancellationToken);

        var consulta = db.Productos.AsNoTracking().Where(p => p.Activo && !p.Eliminado);
        if (categoriaId is { } categoria)
        {
            consulta = consulta.Where(p => p.CategoriaId == categoria);
        }

        var limpio = (texto ?? string.Empty).Trim();
        if (limpio.Length > 0)
        {
            consulta = PorPalabras(consulta, limpio);
        }

        var productos = await consulta
            .Include(p => p.Precios.Where(x => !x.Eliminado && (x.ListaPrecioId == listaDetalle || x.ListaPrecioId == listaClienteId) && x.CantidadMinima == 0))
            .OrderBy(p => p.Nombre + "")
            .Take(Math.Clamp(maximo, 1, 120))
            .ToListAsync(cancellationToken);

        var ids = productos.Select(p => p.Id).ToList();
        var imagenes = await db.ProductoImagenes.AsNoTracking()
            .Where(i => !i.Eliminado && ids.Contains(i.ProductoId))
            .Select(i => new { i.ProductoId, i.Datos, i.ContentType })
            .ToDictionaryAsync(i => i.ProductoId, cancellationToken);

        // Igual que al vender: si la lista del cliente tiene precio para el producto, manda ese; si no, el de Detalle.
        return productos.Select(p =>
        {
            var deCliente = listaClienteId is { } lista && lista != listaDetalle
                ? p.Precios.FirstOrDefault(x => x.ListaPrecioId == lista)
                : null;
            var precio = deCliente ?? p.Precios.FirstOrDefault(x => x.ListaPrecioId == listaDetalle);
            return new ProductoTactilDto(
                p.Id, p.Codigo, p.Nombre, precio?.Precio,
                imagenes.TryGetValue(p.Id, out var imagen) ? $"data:{imagen.ContentType};base64,{Convert.ToBase64String(imagen.Datos)}" : null,
                deCliente is not null);
        }).ToList();
    }

    public async Task<ResultadoPrecio> CalcularPrecioAsync(
        Guid productoId, decimal cantidad, Guid unidadId, Guid? listaClienteId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var producto = await CargarProducto(db).FirstOrDefaultAsync(p => p.Id == productoId && !p.Eliminado, cancellationToken)
            ?? throw new DominioException("El producto no existe en esta caja.");
        var unidad = await db.Unidades.AsNoTracking().FirstOrDefaultAsync(u => u.Id == unidadId, cancellationToken)
            ?? throw new DominioException("La unidad no existe en esta caja.");

        var incluyeItbis = await db.Parametros.AsNoTracking()
            .Where(x => x.Id == ParametrosLocales.IdUnico).Select(x => (bool?)x.PrecioIncluyeItbis).FirstOrDefaultAsync(cancellationToken) ?? true;

        return CalculadoraPrecio.Calcular(
            producto, cantidad, unidad.Id, unidad.PermiteDecimales, await ListaPredeterminadaAsync(db, cancellationToken), listaClienteId, incluyeItbis);
    }

    public async Task<PromocionesCajaDto> ObtenerPromocionesAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var predeterminada = await db.ListasPrecio.Where(l => l.EsPredeterminada && !l.Eliminado).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(cancellationToken);
        if (predeterminada is null)
        {
            return PromocionesCajaDto.Ninguna;
        }

        var promociones = await db.Promociones.AsNoTracking().Where(p => p.Activa && !p.Eliminado).ToListAsync(cancellationToken);
        var sucursal = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => (Guid?)c.SucursalId).FirstOrDefaultAsync(cancellationToken);
        var incluyeItbis = await db.Parametros.AsNoTracking()
            .Where(x => x.Id == ParametrosLocales.IdUnico).Select(x => (bool?)x.PrecioIncluyeItbis).FirstOrDefaultAsync(cancellationToken) ?? true;
        return new PromocionesCajaDto(promociones, predeterminada.Value, sucursal, incluyeItbis);
    }

    public async Task<IReadOnlyList<string>> ListarMotivosDevolucionAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.MotivosDevolucion.AsNoTracking().Where(m => m.Activo && !m.Eliminado).OrderBy(m => m.Nombre).Select(m => m.Nombre).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FormaPagoCajaDto>> ListarFormasPagoAsync(bool soloActivas, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var formas = await db.FormasPago.AsNoTracking().Where(f => !f.Eliminado).ToListAsync(cancellationToken);
        if (formas.Count == 0)
        {
            formas = [.. Comun.Dominio.Ventas.FormaPago.CrearIniciales()];
        }

        return formas.Where(f => !soloActivas || f.Activa)
            .OrderBy(f => f.Tipo).ThenBy(f => f.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(f => new FormaPagoCajaDto(f.Id, f.Nombre, f.Tipo, f.Activa))
            .ToList();
    }

    private static IQueryable<Producto> CargarProducto(CajaDbContext db) =>
        db.Productos.AsNoTracking()
            .Include(p => p.Conversiones.Where(c => !c.Eliminado))
            .Include(p => p.Precios.Where(x => !x.Eliminado))
            .AsSplitQuery();

    private static async Task<Guid> ListaPredeterminadaAsync(CajaDbContext db, CancellationToken cancellationToken) =>
        await db.ListasPrecio.Where(l => l.EsPredeterminada && !l.Eliminado).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(cancellationToken)
        ?? throw new DominioException("La caja no tiene la lista de precios predeterminada. Sincronice con el servidor.");
}
