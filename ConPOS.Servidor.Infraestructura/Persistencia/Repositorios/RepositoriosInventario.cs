using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using ConPOS.Servidor.Infraestructura.Persistencia.Interceptores;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class Transaccion(ConPOSDbContext db) : ITransaccion
{
    public async Task<T> EjecutarAsync<T>(Func<CancellationToken, Task<T>> operacion, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            var anidado = await operacion(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return anidado;
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        // El candado de versiones se toma ANTES que cualquier fila (existencias, rangos…). Si se dejara para el
        // guardado, el panel tendría la fila y esperaría el candado mientras la sincronización, que ya tiene el
        // candado, espera la fila: interbloqueo y una de las dos operaciones fallaba. Todas lo toman en el mismo orden.
        await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({InterceptorAuditoria.CandadoVersiones})", cancellationToken);
        var resultado = await operacion(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return resultado;
    }
}

internal sealed class InventarioRepository(ConPOSDbContext db, TimeProvider reloj) : IInventarioRepository
{
    public async Task<Existencia> ObtenerParaActualizarAsync(Guid productoId, Guid almacenId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("ObtenerParaActualizarAsync requiere una transacción (ITransaccion).");
        }

        // Con cambios sin guardar: ya se bloqueó en esta transacción (otro movimiento del mismo producto).
        var registrada = db.ChangeTracker.Entries<Existencia>()
            .FirstOrDefault(e => e.Entity.ProductoId == productoId && e.Entity.AlmacenId == almacenId);
        if (registrada is { State: EntityState.Added or EntityState.Modified })
        {
            return registrada.Entity;
        }

        // En memoria sin cambios: puede venir de una transacción anterior del mismo contexto y estar desactualizada
        // (otra caja la movió en medio). Se bloquea de nuevo y se relee; si no, se pierden actualizaciones.
        if (registrada is not null)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM existencias WHERE producto_id = {productoId} AND almacen_id = {almacenId} FOR UPDATE", cancellationToken);
            await registrada.ReloadAsync(cancellationToken);
            return registrada.Entity;
        }

        // Crear la fila si no existe, sin carrera entre transacciones (la segunda no hace nada).
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO existencias (id, producto_id, almacen_id, cantidad, costo_promedio, change_version, eliminado, creado_en, creado_por)
            VALUES ({Guid.CreateVersion7()}, {productoId}, {almacenId}, 0, 0, nextval('sync_version'), false, {reloj.GetUtcNow()}, 'sistema')
            ON CONFLICT (producto_id, almacen_id) DO NOTHING
            """, cancellationToken);

        // Bloqueo de fila hasta el fin de la transacción: otro movimiento del mismo producto espera.
        return await db.Existencias
            .FromSqlInterpolated($"SELECT * FROM existencias WHERE producto_id = {productoId} AND almacen_id = {almacenId} FOR UPDATE")
            .SingleAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> ObtenerCantidadesAsync(
        Guid almacenId, IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken) =>
        await db.Existencias.AsNoTracking()
            .Where(e => e.AlmacenId == almacenId && productoIds.Contains(e.ProductoId))
            .ToDictionaryAsync(e => e.ProductoId, e => e.Cantidad, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, decimal>> ObtenerCostosPromedioAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken) =>
        await db.Existencias.AsNoTracking()
            .Where(e => productoIds.Contains(e.ProductoId))
            .GroupBy(e => e.ProductoId)
            .Select(g => new { g.Key, Costo = g.Max(e => e.CostoPromedio) })
            .ToDictionaryAsync(x => x.Key, x => x.Costo, cancellationToken);

    public Task<bool> ExisteMovimientoAsync(Guid movimientoId, CancellationToken cancellationToken) =>
        db.MovimientosInventario.AnyAsync(m => m.Id == movimientoId, cancellationToken);

    public void AgregarMovimiento(MovimientoInventario movimiento) => db.MovimientosInventario.Add(movimiento);

    public async Task<(IReadOnlyList<FilaExistencia> Filas, int Total)> BuscarExistenciasAsync(FiltroExistencias filtro, CancellationToken cancellationToken)
    {
        var consulta =
            from e in db.Existencias.AsNoTracking()
            join p in db.Productos.AsNoTracking() on e.ProductoId equals p.Id
            where !p.Eliminado && !p.EsServicio
            select new { e, p };

        if (filtro.AlmacenId is { } almacenId)
        {
            consulta = consulta.Where(x => x.e.AlmacenId == almacenId);
        }

        if (filtro.SoloNegativas)
        {
            consulta = consulta.Where(x => x.e.Cantidad < 0);
        }

        if (filtro.SoloBajoMinimo)
        {
            consulta = consulta.Where(x => x.p.StockMinimo > 0 && x.e.Cantidad >= 0 && x.e.Cantidad <= x.p.StockMinimo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            // El código alterno se resuelve antes, por su índice: un EXISTS dentro del OR obliga a recorrer la tabla.
            var porAlterno = await db.CodigosBarrasAlternos.Where(c => c.Codigo == filtro.Texto && !c.Eliminado)
                .Select(c => c.ProductoId).ToListAsync(cancellationToken);
            consulta = consulta.Where(x => EF.Functions.ILike(x.p.Nombre, patron, "\\") || EF.Functions.ILike(x.p.Codigo, patron, "\\")
                                           || x.p.CodigoBarras == filtro.Texto
                                           || porAlterno.Contains(x.p.Id));
        }

        var total = await consulta.CountAsync(cancellationToken);
        var filas = await consulta
            .OrderBy(x => x.p.Nombre).ThenBy(x => x.e.AlmacenId)
            .Skip((filtro.Pagina - 1) * filtro.TamanoPagina).Take(filtro.TamanoPagina)
            .Select(x => new FilaExistencia(x.p.Id, x.p.Codigo, x.p.Nombre, x.p.UnidadBaseId, x.p.StockMinimo, x.e.AlmacenId, x.e.Cantidad, x.e.CostoPromedio))
            .ToListAsync(cancellationToken);

        return (filas, total);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> ObtenerCantidadesTotalesAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken cancellationToken) =>
        await db.Existencias.AsNoTracking().Where(e => productoIds.Contains(e.ProductoId))
            .GroupBy(e => e.ProductoId)
            .Select(g => new { g.Key, Cantidad = g.Sum(e => e.Cantidad) })
            .ToDictionaryAsync(x => x.Key, x => x.Cantidad, cancellationToken);

    public async Task<IReadOnlyList<MovimientoInventario>> MovimientosDeLineaAsync(Guid lineaId, CancellationToken cancellationToken) =>
        await db.MovimientosInventario.AsNoTracking().Where(m => m.OrigenLineaId == lineaId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MovimientoInventario>> KardexAsync(Guid productoId, Guid? almacenId, int maximo, CancellationToken cancellationToken) =>
        await db.MovimientosInventario.AsNoTracking()
            .Where(m => m.ProductoId == productoId && (almacenId == null || m.AlmacenId == almacenId))
            .OrderByDescending(m => EF.Property<long>(m, "Orden"))
            .Take(maximo)
            .ToListAsync(cancellationToken);

    public async Task<(int BajoMinimo, int Negativas)> ContarAlertasAsync(CancellationToken cancellationToken)
    {
        var consulta =
            from e in db.Existencias.AsNoTracking()
            join p in db.Productos.AsNoTracking() on e.ProductoId equals p.Id
            where !p.Eliminado && p.Activo
            select new { e.Cantidad, p.StockMinimo };

        var negativas = await consulta.CountAsync(x => x.Cantidad < 0, cancellationToken);
        var bajoMinimo = await consulta.CountAsync(x => x.StockMinimo > 0 && x.Cantidad >= 0 && x.Cantidad <= x.StockMinimo, cancellationToken);
        return (bajoMinimo, negativas);
    }
}

internal sealed class ConteoRepository(ConPOSDbContext db) : IConteoRepository
{
    public Task<ConteoInventario?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.ConteosInventario.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ConteoInventario>> ListarAsync(int maximo, CancellationToken cancellationToken) =>
        await db.ConteosInventario.AsNoTracking().OrderByDescending(c => c.Numero).Take(maximo).ToListAsync(cancellationToken);

    public async Task<int> SiguienteNumeroAsync(CancellationToken cancellationToken) =>
        (await db.ConteosInventario.MaxAsync(c => (int?)c.Numero, cancellationToken) ?? 0) + 1;

    public void Agregar(ConteoInventario conteo) => db.ConteosInventario.Add(conteo);
}

internal sealed class TransferenciaRepository(ConPOSDbContext db) : ITransferenciaRepository
{
    public Task<Transferencia?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Transferencias.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Transferencia>> ListarAsync(int maximo, CancellationToken cancellationToken) =>
        await db.Transferencias.AsNoTracking().OrderByDescending(t => t.Numero).Take(maximo).ToListAsync(cancellationToken);

    public async Task<int> SiguienteNumeroAsync(CancellationToken cancellationToken) =>
        (await db.Transferencias.MaxAsync(t => (int?)t.Numero, cancellationToken) ?? 0) + 1;

    public void Agregar(Transferencia transferencia) => db.Transferencias.Add(transferencia);
}

internal sealed class AlmacenConsultaRepository(ConPOSDbContext db) : IAlmacenConsultaRepository
{
    public async Task<IReadOnlyList<Almacen>> ListarAsync(CancellationToken cancellationToken) =>
        await db.Almacenes.AsNoTracking().Where(a => !a.Eliminado).OrderByDescending(a => a.EsPrincipal).ThenBy(a => a.Nombre).ToListAsync(cancellationToken);

    public Task<Almacen?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Almacenes.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && !a.Eliminado, cancellationToken);

    public Task<Almacen?> ObtenerPrincipalAsync(Guid sucursalId, CancellationToken cancellationToken) =>
        db.Almacenes.AsNoTracking().FirstOrDefaultAsync(a => a.SucursalId == sucursalId && a.EsPrincipal && !a.Eliminado, cancellationToken);
}
