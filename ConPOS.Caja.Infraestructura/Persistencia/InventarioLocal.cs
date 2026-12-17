using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class InventarioLocal(IDbContextFactory<CajaDbContext> fabrica) : IInventarioLocal
{
    public async Task<ExistenciaLocalDto> ObtenerExistenciaAsync(Guid productoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var almacenId = await AlmacenDeLaCajaAsync(db, cancellationToken);
        return (await CalcularAsync(db, almacenId, [productoId], cancellationToken))[productoId];
    }

    public async Task<IReadOnlyList<FaltanteExistenciaDto>> FaltantesAsync(
        IReadOnlyList<(Guid ProductoId, decimal CantidadBase)> lineas, CancellationToken cancellationToken)
    {
        if (lineas.Count == 0)
        {
            return [];
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var almacenId = await AlmacenDeLaCajaAsync(db, cancellationToken);

        // Un servicio no lleva inventario: nunca falta.
        var productoIds = lineas.Select(l => l.ProductoId).Distinct().ToList();
        var servicios = await db.Productos.AsNoTracking().Where(p => productoIds.Contains(p.Id) && p.EsServicio).Select(p => p.Id).ToListAsync(cancellationToken);
        lineas = lineas.Where(l => !servicios.Contains(l.ProductoId)).ToList();
        if (lineas.Count == 0)
        {
            return [];
        }

        var arbol = await ArbolKitsAsync(db, lineas.Select(l => l.ProductoId).ToList(), cancellationToken);

        var requerido = new Dictionary<Guid, decimal>();
        foreach (var (productoId, cantidad) in lineas)
        {
            var hojas = arbol.ContainsKey(productoId) ? InventarioKits.Expandir(productoId, cantidad, arbol) : new Dictionary<Guid, decimal> { [productoId] = cantidad };
            foreach (var (hoja, c) in hojas)
            {
                requerido[hoja] = requerido.GetValueOrDefault(hoja) + c;
            }
        }

        var existencias = await CalcularSimplesAsync(db, almacenId, requerido.Keys.ToList(), cancellationToken);
        var faltan = requerido.Where(r => r.Value > existencias[r.Key].CantidadEstimada).ToList();
        if (faltan.Count == 0)
        {
            return [];
        }

        var ids = faltan.Select(f => f.Key).ToList();
        var nombres = await db.Productos.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => new { p.Codigo, p.Nombre }, cancellationToken);
        return faltan
            .Select(f => new FaltanteExistenciaDto(f.Key, nombres.GetValueOrDefault(f.Key)?.Codigo ?? "?", nombres.GetValueOrDefault(f.Key)?.Nombre ?? "?",
                f.Value, existencias[f.Key].CantidadEstimada))
            .OrderBy(f => f.Codigo)
            .ToList();
    }

    public async Task RegistrarMovimientoAsync(MovimientoLocalDto movimiento, CancellationToken cancellationToken)
    {
        if (movimiento.Cantidad <= 0)
        {
            throw new DominioException("La cantidad del movimiento debe ser mayor que cero.");
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        db.MovimientosInventario.Add(new MovimientoInventarioLocal
        {
            Id = movimiento.Id,
            ProductoId = movimiento.ProductoId,
            AlmacenId = await AlmacenDeLaCajaAsync(db, cancellationToken),
            Tipo = movimiento.Tipo,
            Cantidad = movimiento.Cantidad,
            Referencia = movimiento.Referencia,
            Usuario = movimiento.Usuario,
            Fecha = movimiento.Fecha,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MovimientoLocalDto>> ObtenerPendientesAsync(int maximo, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.MovimientosInventario.AsNoTracking()
            .Where(m => !m.Sincronizado)
            .OrderBy(m => m.Fecha)
            .Take(maximo)
            .Select(m => new MovimientoLocalDto(m.Id, m.ProductoId, m.Tipo, m.Cantidad, m.Referencia, m.Usuario, m.Fecha))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Existencia estimada de varios productos: saldo del servidor + movimientos locales pendientes. La de un kit es la que
    /// alcanza con sus componentes (fase 16).
    /// </summary>
    internal static async Task<Dictionary<Guid, ExistenciaLocalDto>> CalcularAsync(
        CajaDbContext db, Guid almacenId, IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken)
    {
        var arbol = await ArbolKitsAsync(db, productoIds, cancellationToken);
        var kits = productoIds.Where(arbol.ContainsKey).Distinct().ToList();
        if (kits.Count == 0)
        {
            return await CalcularSimplesAsync(db, almacenId, productoIds, cancellationToken);
        }

        // Cada kit se lleva a sus componentes finales (por unidad de kit), también si contiene otros kits.
        var hojas = kits.ToDictionary(k => k, k => InventarioKits.Expandir(k, 1, arbol));
        var simples = await CalcularSimplesAsync(
            db, almacenId, productoIds.Except(kits).Concat(hojas.Values.SelectMany(h => h.Keys)).Distinct().ToList(), cancellationToken);

        var resultado = productoIds.Distinct().Where(id => !kits.Contains(id)).ToDictionary(id => id, id => simples[id]);
        foreach (var kit in kits)
        {
            var deKit = hojas[kit].Select(h => (Existencia: simples[h.Key], Cantidad: h.Value)).ToList();
            var servidor = InventarioKits.Disponible(deKit.Select(c => (c.Existencia.CantidadServidor, c.Cantidad)));
            var estimada = InventarioKits.Disponible(deKit.Select(c => (c.Existencia.CantidadEstimada, c.Cantidad)));
            resultado[kit] = new ExistenciaLocalDto(servidor, estimada - servidor, estimada, deKit.Min(c => c.Existencia.ActualizadaEn));
        }

        return resultado;
    }

    /// <summary>
    /// Componentes directos de los kits indicados y, bajando, de los kits que contengan (copia local). Los componentes que son
    /// servicios se omiten: no llevan inventario, así que ni se mueven ni limitan lo disponible del kit.
    /// </summary>
    internal static async Task<IReadOnlyDictionary<Guid, IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>>> ArbolKitsAsync(
        CajaDbContext db, IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken)
    {
        var arbol = new Dictionary<Guid, IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>>();
        var consultados = new HashSet<Guid>();
        var pendientes = productoIds.Distinct().ToList();
        for (var nivel = 0; nivel <= InventarioKits.ProfundidadMaxima && pendientes.Count > 0; nivel++)
        {
            consultados.UnionWith(pendientes);
            var kits = await db.Productos.AsNoTracking().Where(p => pendientes.Contains(p.Id) && p.EsKit).Select(p => p.Id).ToListAsync(cancellationToken);
            var componentes = await db.ComponentesKit.AsNoTracking().Where(c => kits.Contains(c.KitId) && !c.Eliminado).ToListAsync(cancellationToken);
            var idsComponentes = componentes.Select(c => c.ComponenteId).Distinct().ToList();
            var servicios = await db.Productos.AsNoTracking().Where(p => idsComponentes.Contains(p.Id) && p.EsServicio).Select(p => p.Id).ToListAsync(cancellationToken);
            componentes = componentes.Where(c => !servicios.Contains(c.ComponenteId)).ToList();
            foreach (var grupo in componentes.GroupBy(c => c.KitId))
            {
                arbol[grupo.Key] = grupo.Select(c => (c.ComponenteId, c.Cantidad)).ToList();
            }

            pendientes = componentes.Select(c => c.ComponenteId).Where(id => !consultados.Contains(id)).Distinct().ToList();
        }

        return arbol;
    }

    private static async Task<Dictionary<Guid, ExistenciaLocalDto>> CalcularSimplesAsync(
        CajaDbContext db, Guid almacenId, IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken)
    {
        var conocidas = await db.ExistenciasConocidas.AsNoTracking()
            .Where(e => e.AlmacenId == almacenId && productoIds.Contains(e.ProductoId))
            .ToDictionaryAsync(e => e.ProductoId, cancellationToken);

        var pendientes = await db.MovimientosInventario.AsNoTracking()
            .Where(m => m.AlmacenId == almacenId && !m.Sincronizado && productoIds.Contains(m.ProductoId))
            .Select(m => new { m.ProductoId, m.Tipo, m.Cantidad })
            .ToListAsync(cancellationToken);

        return productoIds.Distinct().ToDictionary(id => id, id =>
        {
            var servidor = conocidas.TryGetValue(id, out var conocida) ? conocida.CantidadServidor : 0m;
            var pendiente = pendientes.Where(p => p.ProductoId == id)
                .Sum(p => TiposMovimiento.EsEntrada(p.Tipo) ? p.Cantidad : -p.Cantidad);
            return new ExistenciaLocalDto(servidor, pendiente, servidor + pendiente, conocida?.ActualizadaEn);
        });
    }

    internal static async Task<Guid> AlmacenDeLaCajaAsync(CajaDbContext db, CancellationToken cancellationToken) =>
        await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => (Guid?)c.AlmacenId).FirstOrDefaultAsync(cancellationToken)
        ?? throw new DominioException("La caja no está registrada.");
}
