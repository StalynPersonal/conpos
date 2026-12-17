using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

/// <remarks>
/// Los consecutivos consideran también lo agregado y aún no guardado (varias salidas de caja en un mismo lote de
/// sincronización); el índice único protege contra dos usuarios que guarden a la vez.
/// </remarks>
internal sealed class ComprasRepository(ConPOSDbContext db) : IComprasRepository
{
    public async Task<IReadOnlyList<Suplidor>> ListarSuplidoresAsync(string? texto, CancellationToken cancellationToken)
    {
        var consulta = db.Suplidores.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var t = texto.Trim().ToLower();
            consulta = consulta.Where(s => s.Nombre.ToLower().Contains(t) || (s.Documento != null && s.Documento.Contains(t)));
        }

        return await consulta.OrderBy(s => s.Nombre).ToListAsync(cancellationToken);
    }

    public Task<Suplidor?> ObtenerSuplidorAsync(Guid id, CancellationToken cancellationToken) =>
        db.Suplidores.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<Suplidor?> ObtenerSuplidorPorDocumentoAsync(string documento, CancellationToken cancellationToken) =>
        db.Suplidores.FirstOrDefaultAsync(s => s.Documento == documento, cancellationToken);

    public void AgregarSuplidor(Suplidor suplidor) => db.Suplidores.Add(suplidor);

    public async Task<long> SiguienteNumeroOrdenAsync(CancellationToken cancellationToken) =>
        Math.Max(await db.OrdenesCompra.MaxAsync(o => (long?)o.Numero, cancellationToken) ?? 0, db.OrdenesCompra.Local.Select(o => o.Numero).DefaultIfEmpty().Max()) + 1;

    public Task<OrdenCompra?> ObtenerOrdenAsync(Guid id, CancellationToken cancellationToken) =>
        db.OrdenesCompra.Include(o => o.Lineas).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrdenCompra>> ListarOrdenesAsync(bool soloAbiertas, CancellationToken cancellationToken)
    {
        var consulta = db.OrdenesCompra.AsNoTracking().Include(o => o.Lineas).AsQueryable();
        if (soloAbiertas)
        {
            consulta = consulta.Where(o => o.Estado == EstadoOrdenCompra.Pendiente || o.Estado == EstadoOrdenCompra.Parcial);
        }

        return await consulta.OrderByDescending(o => o.Numero).Take(300).ToListAsync(cancellationToken);
    }

    public void AgregarOrden(OrdenCompra orden) => db.OrdenesCompra.Add(orden);

    public async Task<long> SiguienteNumeroRecepcionAsync(CancellationToken cancellationToken) =>
        Math.Max(await db.RecepcionesCompra.MaxAsync(r => (long?)r.Numero, cancellationToken) ?? 0, db.RecepcionesCompra.Local.Select(r => r.Numero).DefaultIfEmpty().Max()) + 1;

    public Task<RecepcionCompra?> ObtenerRecepcionAsync(Guid id, CancellationToken cancellationToken) =>
        db.RecepcionesCompra.AsNoTracking().Include(r => r.Lineas).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RecepcionCompra>> ListarRecepcionesAsync(int maximo, CancellationToken cancellationToken) =>
        await db.RecepcionesCompra.AsNoTracking().Include(r => r.Lineas).OrderByDescending(r => r.Numero).Take(maximo).ToListAsync(cancellationToken);

    public void AgregarRecepcion(RecepcionCompra recepcion) => db.RecepcionesCompra.Add(recepcion);

    public async Task<IReadOnlyList<LineaRecepcionPorVencer>> ListarLineasPorVencerAsync(
        DateOnly hasta, bool incluirVencidos, DateOnly hoy, Guid? almacenId, CancellationToken cancellationToken) =>
        await (from l in db.Set<LineaRecepcion>().AsNoTracking()
               join r in db.RecepcionesCompra.AsNoTracking() on l.RecepcionId equals r.Id
               where l.FechaVencimiento != null
                     && l.FechaVencimiento <= hasta
                     && (incluirVencidos || l.FechaVencimiento >= hoy)
                     && (almacenId == null || r.AlmacenId == almacenId)
               orderby l.FechaVencimiento
               select new LineaRecepcionPorVencer(
                   l.ProductoId, l.Codigo, l.Descripcion, l.FechaVencimiento!.Value, l.Cantidad,
                   r.SuplidorId, r.AlmacenId, r.Numero, r.Fecha, r.Referencia))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CuentaPorPagar>> ListarCuentasPendientesAsync(Guid? suplidorId, CancellationToken cancellationToken)
    {
        var consulta = db.CuentasPagar.Where(c => c.Estado == EstadoCuentaPorPagar.Pendiente);
        if (suplidorId is { } id)
        {
            consulta = consulta.Where(c => c.SuplidorId == id);
        }

        return await consulta.OrderBy(c => c.Fecha).ToListAsync(cancellationToken);
    }

    public void AgregarCuenta(CuentaPorPagar cuenta) => db.CuentasPagar.Add(cuenta);

    public async Task<long> SiguienteNumeroPagoAsync(CancellationToken cancellationToken) =>
        Math.Max(await db.PagosSuplidor.MaxAsync(p => (long?)p.Numero, cancellationToken) ?? 0, db.PagosSuplidor.Local.Select(p => p.Numero).DefaultIfEmpty().Max()) + 1;

    public Task<PagoSuplidor?> ObtenerPagoAsync(Guid id, CancellationToken cancellationToken) =>
        db.PagosSuplidor.AsNoTracking().Include(p => p.Aplicaciones).FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CuentaPorPagar>> ObtenerCuentasAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.CuentasPagar.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PagoSuplidor>> ListarPagosAsync(Guid? suplidorId, int maximo, CancellationToken cancellationToken)
    {
        var consulta = db.PagosSuplidor.AsNoTracking();
        if (suplidorId is { } id)
        {
            consulta = consulta.Where(p => p.SuplidorId == id);
        }

        return await consulta.OrderByDescending(p => p.Numero).Take(maximo).ToListAsync(cancellationToken);
    }

    public void AgregarPago(PagoSuplidor pago) => db.PagosSuplidor.Add(pago);

    public async Task<long> SiguienteNumeroNotaAsync(CancellationToken cancellationToken) =>
        (await db.NotasSuplidor.MaxAsync(n => (long?)n.Numero, cancellationToken) ?? 0) + 1;

    public Task<bool> ExisteNotaAsync(Guid suplidorId, string ncf, CancellationToken cancellationToken) =>
        db.NotasSuplidor.AnyAsync(n => n.SuplidorId == suplidorId && n.Ncf == ncf, cancellationToken);

    public async Task<IReadOnlyList<NotaSuplidor>> ListarNotasAsync(Guid? suplidorId, int maximo, CancellationToken cancellationToken) =>
        await db.NotasSuplidor.AsNoTracking().Include(n => n.Lineas)
            .Where(n => suplidorId == null || n.SuplidorId == suplidorId)
            .OrderByDescending(n => n.Numero).Take(maximo).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<NotaSuplidor>> ListarNotasPorFechaComprobanteAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken) =>
        await db.NotasSuplidor.AsNoTracking().Where(n => n.FechaComprobante >= desde && n.FechaComprobante <= hasta).ToListAsync(cancellationToken);

    public void AgregarNota(NotaSuplidor nota) => db.NotasSuplidor.Add(nota);

    public async Task<IReadOnlyList<CategoriaGasto>> ListarCategoriasAsync(CancellationToken cancellationToken) =>
        await db.CategoriasGasto.AsNoTracking().OrderBy(c => c.Nombre).ToListAsync(cancellationToken);

    public Task<CategoriaGasto?> ObtenerCategoriaAsync(Guid id, CancellationToken cancellationToken) =>
        db.CategoriasGasto.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void AgregarCategoria(CategoriaGasto categoria) => db.CategoriasGasto.Add(categoria);

    public async Task<long> SiguienteNumeroGastoAsync(CancellationToken cancellationToken) =>
        Math.Max(await db.Gastos.MaxAsync(g => (long?)g.Numero, cancellationToken) ?? 0, db.Gastos.Local.Select(g => g.Numero).DefaultIfEmpty().Max()) + 1;

    public Task<Gasto?> ObtenerGastoAsync(Guid id, CancellationToken cancellationToken) =>
        db.Gastos.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    /// <remarks>Con <paramref name="soloPorClasificar"/> se ignora el período: un pendiente se muestra siempre.</remarks>
    public async Task<IReadOnlyList<Gasto>> ListarGastosAsync(DateTimeOffset desde, DateTimeOffset hasta, bool soloPorClasificar, CancellationToken cancellationToken)
    {
        var consulta = soloPorClasificar
            ? db.Gastos.AsNoTracking().Where(g => g.PorClasificar)
            : db.Gastos.AsNoTracking().Where(g => g.Fecha >= desde && g.Fecha < hasta);
        return await consulta.OrderByDescending(g => g.Fecha).Take(1000).ToListAsync(cancellationToken);
    }

    public void AgregarGasto(Gasto gasto) => db.Gastos.Add(gasto);
}
