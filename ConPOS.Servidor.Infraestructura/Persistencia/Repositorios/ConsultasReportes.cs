using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

/// <summary>
/// Consultas de solo lectura de los reportes. El costo de cada línea vendida o devuelta sale de su movimiento de
/// inventario (mismo Id que la línea), que guarda el costo promedio vigente al momento de aplicarse. En un kit son los
/// movimientos de sus componentes (OrigenLineaId = la línea, fase 16).
/// </summary>
internal sealed class ConsultasReportes(ConPOSDbContext db) : IConsultasReportes
{
    public async Task<IReadOnlyList<LineaVendidaFila>> LineasVendidasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        await (from v in db.Ventas.AsNoTracking()
               where v.Fecha >= desde && v.Fecha < hasta
               from l in v.Lineas
               join p in db.Productos on l.ProductoId equals p.Id
               join c in db.Categorias on p.CategoriaId equals c.Id
               join lp in db.ListasPrecio on l.ListaPrecioId equals (Guid?)lp.Id into listas
               from lp in listas.DefaultIfEmpty()
               select new LineaVendidaFila(v.Fecha, v.NumeroCaja, v.Usuario, l.ProductoId, l.Codigo, l.Descripcion, c.Nombre,
                   lp == null ? null : lp.Nombre, l.Etiqueta, l.CantidadBase, l.BaseImponible, l.Itbis, l.Total,
                   db.MovimientosInventario.Where(m => m.Id == l.Id || m.OrigenLineaId == l.Id).Sum(m => (decimal?)(m.CostoUnitario * m.Cantidad)) ?? 0m,
                   v.Id, l.DescuentoPromocion, l.PromocionNombre, l.DescuentoFactura, v.PromocionFacturaNombre))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VentaFila>> VentasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        (await db.Ventas.AsNoTracking().Include(v => v.Pagos)
            .Where(v => v.Fecha >= desde && v.Fecha < hasta)
            .ToListAsync(cancellationToken))
        .Select(v => new VentaFila(v.Id, v.Fecha, v.NumeroCaja, v.Usuario, v.ClienteDocumento, v.TipoComprobante, v.ENcf, v.Itbis, v.Total, v.Cambio,
            v.Pagos.Select(p => new PagoFila(p.Metodo, p.Monto)).ToList()))
        .ToList();

    public async Task<IReadOnlyList<DevolucionFila>> DevolucionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken)
    {
        var devoluciones = await db.Devoluciones.AsNoTracking().Where(d => d.Fecha >= desde && d.Fecha < hasta).ToListAsync(cancellationToken);
        var ids = devoluciones.Select(d => d.Id).ToList();
        var lineas = await (from d in db.Devoluciones.AsNoTracking()
                            where ids.Contains(d.Id)
                            from l in d.Lineas
                            join p in db.Productos on l.ProductoId equals p.Id
                            join c in db.Categorias on p.CategoriaId equals c.Id
                            select new { d.Id, l.ProductoId, l.Codigo, l.Descripcion, Categoria = c.Nombre, l.CantidadBase, l.Total, l.TasaItbis,
                                Costo = db.MovimientosInventario.Where(m => m.Id == l.Id || m.OrigenLineaId == l.Id)
                                    .Sum(m => (decimal?)(m.CostoUnitario * m.Cantidad)) ?? 0m })
            .ToListAsync(cancellationToken);
        var porDevolucion = lineas.ToLookup(l => l.Id);
        return devoluciones.Select(d => new DevolucionFila(d.Fecha, d.NumeroCaja, d.Usuario, d.ClienteDocumento, d.ENcf, d.ENcfOriginal, d.FormaReembolso,
                d.Itbis, d.Total,
                porDevolucion[d.Id].Select(l => new LineaDevueltaFila(l.ProductoId, l.Codigo, l.Descripcion, l.Categoria, l.CantidadBase,
                    Comun.Dominio.Catalogo.Itbis.Desglosar(l.Total, l.TasaItbis).BaseImponible, l.Costo)).ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<RecepcionCompra>> RecepcionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        await db.RecepcionesCompra.AsNoTracking().Where(r => r.Fecha >= desde && r.Fecha < hasta).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RecepcionCompra>> RecepcionesPorFechaComprobanteAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken) =>
        await db.RecepcionesCompra.AsNoTracking().Where(r => r.FechaComprobante >= desde && r.FechaComprobante <= hasta).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Gasto>> GastosAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        await db.Gastos.AsNoTracking().Where(g => g.Fecha >= desde && g.Fecha < hasta).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ExistenciaFila>> ExistenciasAsync(Guid? almacenId, CancellationToken cancellationToken) =>
        await (from e in db.Existencias.AsNoTracking()
               where almacenId == null || e.AlmacenId == almacenId
               join p in db.Productos on e.ProductoId equals p.Id
               where !p.EsServicio
               join c in db.Categorias on p.CategoriaId equals c.Id
               join a in db.Almacenes on e.AlmacenId equals a.Id
               select new ExistenciaFila(a.Nombre, p.Codigo, p.Nombre, c.Nombre, e.Cantidad, e.CostoPromedio, p.StockMinimo))
            .ToListAsync(cancellationToken);

    /// <summary>Kits activos con sus componentes FINALES por unidad de kit (los kits dentro de kits se expanden).</summary>
    public async Task<IReadOnlyList<KitFila>> KitsAsync(CancellationToken cancellationToken)
    {
        var componentes = await (from c in db.ComponentesKit.AsNoTracking()
                                 where !c.Eliminado
                                 join k in db.Productos on c.KitId equals k.Id
                                 where k.EsKit && !k.Eliminado
                                 where !db.Productos.Any(s => s.Id == c.ComponenteId && s.EsServicio)   // los servicios no llevan inventario
                                 select new { c.KitId, c.ComponenteId, c.Cantidad })
            .ToListAsync(cancellationToken);
        if (componentes.Count == 0)
        {
            return [];
        }

        var arbol = componentes.GroupBy(c => c.KitId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>)g.Select(c => (c.ComponenteId, c.Cantidad)).ToList());
        var ids = arbol.Keys.Concat(componentes.Select(c => c.ComponenteId)).Distinct().ToList();
        var productos = await db.Productos.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Codigo, p.Nombre, p.StockMinimo, p.Activo }).ToDictionaryAsync(p => p.Id, cancellationToken);

        return arbol.Keys.Where(id => productos.TryGetValue(id, out var kit) && kit.Activo)
            .Select(id => new KitFila(productos[id].Codigo, productos[id].Nombre, productos[id].StockMinimo,
                InventarioKits.Expandir(id, 1, arbol).Where(h => productos.ContainsKey(h.Key))
                    .Select(h => new ComponenteKitFila(productos[h.Key].Codigo, productos[h.Key].Nombre, h.Value)).ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<MovimientosPorTipoFila>> MovimientosPorTipoAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        (await db.MovimientosInventario.AsNoTracking()
            .Where(m => m.Fecha >= desde && m.Fecha < hasta)
            .GroupBy(m => m.Tipo)
            .Select(g => new { Tipo = g.Key, Movimientos = g.Count(), Unidades = g.Sum(m => m.Cantidad), Valor = g.Sum(m => m.Cantidad * m.CostoUnitario) })
            .ToListAsync(cancellationToken))
        .Select(g => new MovimientosPorTipoFila(g.Tipo, g.Movimientos, g.Unidades, decimal.Round(g.Valor, 2, MidpointRounding.AwayFromZero)))
        .ToList();

    public async Task<IReadOnlyList<CierreFila>> CierresAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        await (from t in db.Turnos.AsNoTracking()
               where t.AbiertoEn >= desde && t.AbiertoEn < hasta
               join c in db.Terminales on t.TerminalId equals c.Id
               select new CierreFila(c.Numero, t.NombreUsuario, t.AbiertoEn, t.Estado != EstadoTurno.Abierto ? t.CerradoEn : null, t.FondoInicial,
                   t.TotalVendido, t.EfectivoEsperado, t.EfectivoContado, t.Diferencia, t.MotivoDiferencia))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ComprobantesFila>> ComprobantesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        (await db.ComprobantesFiscales.AsNoTracking()
            .Where(c => c.FechaFirma >= desde && c.FechaFirma < hasta)
            .GroupBy(c => new { c.Tipo, c.Estado })
            .Select(g => new { g.Key.Tipo, g.Key.Estado, Cantidad = g.Count(), Monto = g.Sum(c => c.MontoTotal) })
            .ToListAsync(cancellationToken))
        .Select(g => new ComprobantesFila(g.Tipo, g.Estado, g.Cantidad, g.Monto))
        .ToList();
}
