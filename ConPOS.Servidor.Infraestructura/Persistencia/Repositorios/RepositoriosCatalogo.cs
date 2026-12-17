using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class UnidadRepository(ConPOSDbContext db) : IUnidadRepository
{
    public async Task<IReadOnlyList<Unidad>> ListarAsync(bool soloActivas, CancellationToken cancellationToken) =>
        await db.Unidades.Where(u => !u.Eliminado && (!soloActivas || u.Activa)).OrderBy(u => u.Codigo).ToListAsync(cancellationToken);

    public Task<Unidad?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Unidades.FirstOrDefaultAsync(u => u.Id == id && !u.Eliminado, cancellationToken);

    public Task<bool> ExisteCodigoAsync(string codigo, Guid? excluirId, CancellationToken cancellationToken) =>
        db.Unidades.AnyAsync(u => u.Codigo == codigo && !u.Eliminado && u.Id != excluirId, cancellationToken);

    public void Agregar(Unidad unidad) => db.Unidades.Add(unidad);
}

internal sealed class ProductoImagenRepository(ConPOSDbContext db) : IProductoImagenRepository
{
    // Incluye la quitada (sin filtro de Eliminado) para poder reactivarla al volver a poner una imagen.
    public Task<ProductoImagen?> ObtenerPorProductoAsync(Guid productoId, CancellationToken cancellationToken) =>
        db.ProductoImagenes.FirstOrDefaultAsync(i => i.ProductoId == productoId, cancellationToken);

    public async Task<IReadOnlySet<Guid>> IdsConImagenAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken)
    {
        if (productoIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = await db.ProductoImagenes.AsNoTracking()
            .Where(i => !i.Eliminado && productoIds.Contains(i.ProductoId))
            .Select(i => i.ProductoId)
            .ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public void Agregar(ProductoImagen imagen) => db.ProductoImagenes.Add(imagen);
}

internal sealed class CategoriaRepository(ConPOSDbContext db) : ICategoriaRepository
{
    public async Task<IReadOnlyList<Categoria>> ListarAsync(bool soloActivas, CancellationToken cancellationToken) =>
        await db.Categorias.Where(c => !c.Eliminado && (!soloActivas || c.Activa)).OrderBy(c => c.Nombre).ToListAsync(cancellationToken);

    public Task<Categoria?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Categorias.FirstOrDefaultAsync(c => c.Id == id && !c.Eliminado, cancellationToken);

    public void Agregar(Categoria categoria) => db.Categorias.Add(categoria);
}

internal sealed class MarcaRepository(ConPOSDbContext db) : IMarcaRepository
{
    public async Task<IReadOnlyList<Marca>> ListarAsync(bool soloActivas, CancellationToken cancellationToken) =>
        await db.Marcas.Where(m => !m.Eliminado && (!soloActivas || m.Activa)).OrderBy(m => m.Nombre).ToListAsync(cancellationToken);

    public Task<Marca?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Marcas.FirstOrDefaultAsync(m => m.Id == id && !m.Eliminado, cancellationToken);

    public void Agregar(Marca marca) => db.Marcas.Add(marca);
}

internal sealed class FormaPagoRepository(ConPOSDbContext db) : IFormaPagoRepository
{
    public async Task<IReadOnlyList<Comun.Dominio.Ventas.FormaPago>> ListarAsync(bool soloActivas, CancellationToken cancellationToken) =>
        await db.FormasPago.Where(f => !f.Eliminado && (!soloActivas || f.Activa)).OrderBy(f => f.Tipo).ThenBy(f => f.Nombre).ToListAsync(cancellationToken);

    public Task<Comun.Dominio.Ventas.FormaPago?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.FormasPago.FirstOrDefaultAsync(f => f.Id == id && !f.Eliminado, cancellationToken);

    public async Task<bool> EnUsoAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Ventas.AnyAsync(v => v.Pagos.Any(p => p.FormaPagoId == id), cancellationToken)
        || await db.Abonos.AnyAsync(a => a.FormaPagoId == id, cancellationToken)
        || await db.Turnos.AnyAsync(t => t.CuadreMetodos.Any(m => m.FormaPagoId == id), cancellationToken);

    public void Agregar(Comun.Dominio.Ventas.FormaPago forma) => db.FormasPago.Add(forma);
}

internal sealed class MotivoDevolucionRepository(ConPOSDbContext db) : IMotivoDevolucionRepository
{
    public async Task<IReadOnlyList<MotivoDevolucion>> ListarAsync(bool soloActivos, CancellationToken cancellationToken) =>
        await db.MotivosDevolucion.Where(m => !m.Eliminado && (!soloActivos || m.Activo)).OrderBy(m => m.Nombre).ToListAsync(cancellationToken);

    public Task<MotivoDevolucion?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.MotivosDevolucion.FirstOrDefaultAsync(m => m.Id == id && !m.Eliminado, cancellationToken);

    public void Agregar(MotivoDevolucion motivo) => db.MotivosDevolucion.Add(motivo);
}

internal sealed class ListaPrecioRepository(ConPOSDbContext db) : IListaPrecioRepository
{
    public async Task<IReadOnlyList<ListaPrecio>> ListarAsync(bool soloActivas, CancellationToken cancellationToken) =>
        await db.ListasPrecio.Where(l => !l.Eliminado && (!soloActivas || l.Activa))
            .OrderByDescending(l => l.EsPredeterminada).ThenBy(l => l.Nombre).ToListAsync(cancellationToken);

    public Task<ListaPrecio?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.ListasPrecio.FirstOrDefaultAsync(l => l.Id == id && !l.Eliminado, cancellationToken);

    public Task<ListaPrecio?> ObtenerPredeterminadaAsync(CancellationToken cancellationToken) =>
        db.ListasPrecio.FirstOrDefaultAsync(l => l.EsPredeterminada && !l.Eliminado, cancellationToken);

    public void Agregar(ListaPrecio lista) => db.ListasPrecio.Add(lista);
}

internal sealed class ProductoRepository(ConPOSDbContext db) : IProductoRepository
{
    public async Task<(IReadOnlyList<Producto> Elementos, int Total)> BuscarAsync(FiltroProductos filtro, CancellationToken cancellationToken)
    {
        var consulta = db.Productos.Where(p => !p.Eliminado);

        if (filtro.SoloActivos)
        {
            consulta = consulta.Where(p => p.Activo);
        }

        if (filtro.CategoriaId is { } categoriaId)
        {
            consulta = consulta.Where(p => p.CategoriaId == categoriaId);
        }

        var porTexto = false;
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var texto = filtro.Texto.Trim();

            // Código o código de barras exacto (lo que manda el lector): si existe, es la respuesta. Se buscan los ids por
            // separado, cada uno por su índice; en un solo OR con los EXISTS, PostgreSQL recorría la tabla (~45 ms).
            var codigo = texto.ToUpperInvariant();
            var ids = texto.Contains(' ') ? [] : await db.Productos.Where(p => !p.Eliminado && (p.Codigo == codigo || p.CodigoBarras == texto)).Select(p => p.Id)
                .Concat(db.ConversionesUnidad.Where(c => c.CodigoBarras == texto && !c.Eliminado).Select(c => c.ProductoId))
                .Concat(db.CodigosBarrasAlternos.Where(c => c.Codigo == texto && !c.Eliminado).Select(c => c.ProductoId))
                .Distinct()
                .ToListAsync(cancellationToken);
            var exactos = consulta.Where(p => ids.Contains(p.Id));
            if (ids.Count > 0 && await exactos.AnyAsync(cancellationToken))
            {
                consulta = exactos;
            }
            else
            {
                var patron = $"%{EscaparLike(texto)}%";
                consulta = consulta.Where(p =>
                    EF.Functions.ILike(p.Nombre, patron, "\\")
                    || EF.Functions.ILike(p.Codigo, patron, "\\"));
                porTexto = true;
            }
        }

        var total = await consulta.CountAsync(cancellationToken);

        // Con texto se ordena por una expresión (nombre || '') a propósito: con "ORDER BY nombre LIMIT 25" PostgreSQL recorre
        // el índice de nombre en orden y descarta fila por fila hasta juntar 25 ("pintura" está a mitad del alfabeto: ~38,000
        // filas, ~60 ms). Así usa los índices de trigramas y ordena solo lo que coincide (~13 ms). Sin texto, el índice es lo mejor.
        var ordenada = porTexto ? consulta.OrderBy(p => p.Nombre + "") : consulta.OrderBy(p => p.Nombre);
        var elementos = await ordenada
            .Include(p => p.Precios.Where(x => !x.Eliminado))
            .Skip((filtro.Pagina - 1) * filtro.TamanoPagina)
            .Take(filtro.TamanoPagina)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return (elementos, total);
    }

    public Task<Producto?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Productos
            .Include(p => p.Conversiones.Where(c => !c.Eliminado))
            .Include(p => p.Precios.Where(x => !x.Eliminado))
            .Include(p => p.Componentes.Where(c => !c.Eliminado))
            .Include(p => p.CodigosAlternos.Where(c => !c.Eliminado))
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id && !p.Eliminado, cancellationToken);

    public Task<bool> ExisteCodigoAsync(string codigo, Guid? excluirProductoId, CancellationToken cancellationToken) =>
        db.Productos.AnyAsync(p => p.Codigo == codigo && !p.Eliminado && p.Id != excluirProductoId, cancellationToken);

    public async Task<IReadOnlyDictionary<string, Guid>> ObtenerIdsPorCodigoAsync(IReadOnlyCollection<string> codigos, CancellationToken cancellationToken)
    {
        var resultado = new Dictionary<string, Guid>();
        foreach (var lote in codigos.Chunk(1000))
        {
            foreach (var p in await db.Productos.AsNoTracking().Where(p => lote.Contains(p.Codigo) && !p.Eliminado).Select(p => new { p.Codigo, p.Id }).ToListAsync(cancellationToken))
            {
                resultado[p.Codigo] = p.Id;
            }
        }

        return resultado;
    }

    public async Task<bool> ExisteCodigoBarrasAsync(string codigoBarras, Guid? excluirProductoId, CancellationToken cancellationToken) =>
        await db.Productos.AnyAsync(p => p.CodigoBarras == codigoBarras && !p.Eliminado && p.Id != excluirProductoId, cancellationToken)
        || await db.ConversionesUnidad.AnyAsync(c => c.CodigoBarras == codigoBarras && !c.Eliminado && c.ProductoId != excluirProductoId, cancellationToken)
        || await db.CodigosBarrasAlternos.AnyAsync(c => c.Codigo == codigoBarras && !c.Eliminado && c.ProductoId != excluirProductoId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, (string Codigo, string Nombre)>> ObtenerNombresAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Productos.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.Codigo, p.Nombre), cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, TasaItbis>> ObtenerTasasItbisAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Productos.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.TasaItbis, cancellationToken);

    public void Agregar(Producto producto) => db.Productos.Add(producto);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ComponenteKit>>> ObtenerComponentesAsync(
        IReadOnlyCollection<Guid> kitIds, CancellationToken cancellationToken) =>
        (await db.ComponentesKit.AsNoTracking()
            .Where(c => kitIds.Contains(c.KitId) && !c.Eliminado && db.Productos.Any(p => p.Id == c.KitId && p.EsKit))
            .ToListAsync(cancellationToken))
        .GroupBy(c => c.KitId)
        .ToDictionary(g => g.Key, g => (IReadOnlyList<ComponenteKit>)g.OrderBy(c => c.ComponenteId).ToList());

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>>> ObtenerArbolKitsAsync(
        IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken)
    {
        var arbol = new Dictionary<Guid, IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>>();
        var consultados = new HashSet<Guid>();
        var pendientes = productoIds.Distinct().ToList();
        for (var nivel = 0; nivel <= InventarioKits.ProfundidadMaxima && pendientes.Count > 0; nivel++)
        {
            consultados.UnionWith(pendientes);
            var componentes = await ObtenerComponentesAsync(pendientes, cancellationToken);

            // Los servicios no llevan inventario: no se mueven ni limitan lo disponible del kit.
            var ids = componentes.Values.SelectMany(l => l).Select(c => c.ComponenteId).Distinct().ToList();
            var servicios = await db.Productos.Where(p => ids.Contains(p.Id) && p.EsServicio).Select(p => p.Id).ToListAsync(cancellationToken);
            foreach (var (kit, lista) in componentes)
            {
                arbol[kit] = lista.Where(c => !servicios.Contains(c.ComponenteId)).Select(c => (c.ComponenteId, c.Cantidad)).ToList();
            }

            pendientes = componentes.Values.SelectMany(l => l).Select(c => c.ComponenteId).Where(id => !consultados.Contains(id)).Distinct().ToList();
        }

        return arbol;
    }

    public Task<bool> EsKitAsync(Guid productoId, CancellationToken cancellationToken) =>
        db.Productos.AnyAsync(p => p.Id == productoId && p.EsKit, cancellationToken);

    public Task<bool> EsServicioAsync(Guid productoId, CancellationToken cancellationToken) =>
        db.Productos.AnyAsync(p => p.Id == productoId && p.EsServicio, cancellationToken);

    public async Task<bool> TieneMovimientosAsync(Guid productoId, CancellationToken cancellationToken) =>
        await db.MovimientosInventario.AnyAsync(m => m.ProductoId == productoId, cancellationToken)
        || await db.Existencias.AnyAsync(e => e.ProductoId == productoId && e.Cantidad != 0, cancellationToken)
        || await db.Ventas.AnyAsync(v => v.Lineas.Any(l => l.ProductoId == productoId), cancellationToken)
        || await db.Cotizaciones.AnyAsync(c => c.Lineas.Any(l => l.ProductoId == productoId), cancellationToken)
        || await db.OrdenesCompra.AnyAsync(o => o.Lineas.Any(l => l.ProductoId == productoId), cancellationToken)
        || await db.ConteosInventario.AnyAsync(c => c.Lineas.Any(l => l.ProductoId == productoId), cancellationToken)
        || await db.Transferencias.AnyAsync(t => t.Lineas.Any(l => l.ProductoId == productoId), cancellationToken)
        || await db.ComponentesKit.AnyAsync(c => c.ComponenteId == productoId && !c.Eliminado, cancellationToken);

    private static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
