using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class CatalogoLocal(IDbContextFactory<CajaDbContext> fabrica) : ICatalogoLocal
{
    public async Task<IReadOnlyList<ProductoEncontradoDto>> BuscarAsync(string texto, int maximo, CancellationToken cancellationToken)
    {
        var limpio = (texto ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            return [];
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var listaDetalle = await ListaPredeterminadaAsync(db, cancellationToken);
        var patron = $"%{limpio.Replace("%", "").Replace("_", "")}%";

        var productos = await db.Productos.AsNoTracking()
            .Where(p => p.Activo && !p.Eliminado)
            .Where(p => EF.Functions.Like(p.Nombre, patron)
                        || EF.Functions.Like(p.Codigo, patron)
                        || p.CodigoBarras == limpio
                        || p.Conversiones.Any(c => c.CodigoBarras == limpio && !c.Eliminado))
            .Include(p => p.Precios.Where(x => !x.Eliminado && x.ListaPrecioId == listaDetalle && x.CantidadMinima == 0))
            .OrderBy(p => p.Nombre)
            .Take(Math.Clamp(maximo, 1, 100))
            .ToListAsync(cancellationToken);

        var unidades = await db.Unidades.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Codigo, cancellationToken);

        // Existencia estimada (solo si la caja ya está registrada y sabe de qué almacén vende).
        var almacenId = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => (Guid?)c.AlmacenId).FirstOrDefaultAsync(cancellationToken);
        var existencias = almacenId is { } almacen
            ? await InventarioLocal.CalcularAsync(db, almacen, productos.Select(p => p.Id).ToList(), cancellationToken)
            : [];

        return productos.Select(p => new ProductoEncontradoDto(
            p.Id, p.Codigo, p.CodigoBarras, p.Nombre, unidades.GetValueOrDefault(p.UnidadBaseId, "—"),
            p.Precios.FirstOrDefault()?.Precio,
            existencias.TryGetValue(p.Id, out var existencia) ? existencia.CantidadEstimada : null)).ToList();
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
        var unidadesVenta = new List<UnidadVentaDto>();
        if (unidades.TryGetValue(producto.UnidadBaseId, out var unidadBase))
        {
            unidadesVenta.Add(new UnidadVentaDto(unidadBase.Id, unidadBase.Codigo, unidadBase.Nombre, 1m, unidadBase.PermiteDecimales, producto.CodigoBarras));
        }

        unidadesVenta.AddRange(producto.ConversionesVigentes()
            .Where(c => unidades.ContainsKey(c.UnidadId))
            .Select(c => new UnidadVentaDto(c.UnidadId, unidades[c.UnidadId].Codigo, unidades[c.UnidadId].Nombre, c.Factor,
                unidades[c.UnidadId].PermiteDecimales, c.CodigoBarras)));

        return new ProductoVentaDto(producto.Id, producto.Codigo, producto.Nombre, producto.TasaItbis, unidadesVenta, unidadSugerida!.Value);
    }

    public async Task<ResultadoPrecio> CalcularPrecioAsync(
        Guid productoId, decimal cantidad, Guid unidadId, Guid? listaClienteId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var producto = await CargarProducto(db).FirstOrDefaultAsync(p => p.Id == productoId && !p.Eliminado, cancellationToken)
            ?? throw new DominioException("El producto no existe en esta caja.");
        var unidad = await db.Unidades.AsNoTracking().FirstOrDefaultAsync(u => u.Id == unidadId, cancellationToken)
            ?? throw new DominioException("La unidad no existe en esta caja.");

        return CalculadoraPrecio.Calcular(
            producto, cantidad, unidad.Id, unidad.PermiteDecimales, await ListaPredeterminadaAsync(db, cancellationToken), listaClienteId);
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
