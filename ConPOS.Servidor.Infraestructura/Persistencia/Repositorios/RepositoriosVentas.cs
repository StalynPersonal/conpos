using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using ConPOS.Servidor.Infraestructura.Persistencia.Interceptores;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class VentaRepository(ConPOSDbContext db) : IVentaRepository
{
    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken) => db.Ventas.AnyAsync(v => v.Id == id, cancellationToken);

    public Task<bool> ExisteENcfAsync(string encf, CancellationToken cancellationToken) => db.Ventas.AnyAsync(v => v.ENcf == encf, cancellationToken);

    public Task<Venta?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Ventas.AsNoTracking().Include(v => v.Lineas).Include(v => v.Pagos).AsSplitQuery().FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public Task<Venta?> ObtenerPorENcfAsync(string encf, CancellationToken cancellationToken) =>
        db.Ventas.AsNoTracking().Include(v => v.Lineas).Include(v => v.Pagos).AsSplitQuery().FirstOrDefaultAsync(v => v.ENcf == encf, cancellationToken);

    public async Task<decimal> UsadoComoPagoAsync(string encfNota, Guid excluirTerminalId, CancellationToken cancellationToken) =>
        await db.Ventas.AsNoTracking()
            .Where(v => v.TerminalId != excluirTerminalId)
            .SelectMany(v => v.Pagos)
            .Where(p => p.Metodo == MetodoPago.NotaCredito && p.Referencia == encfNota)
            .SumAsync(p => (decimal?)p.Monto, cancellationToken) ?? 0m;

    public void Agregar(Venta venta) => db.Ventas.Add(venta);

    public async Task<IReadOnlyList<VentasPorCaja>> ResumirAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken)
    {
        var filas = await db.Ventas.AsNoTracking()
            .Where(v => v.Fecha >= desde && v.Fecha < hasta)
            .GroupBy(v => v.NumeroCaja)
            .Select(g => new { Caja = g.Key, Cantidad = g.Count(), Total = g.Sum(v => v.Total) })
            .OrderBy(g => g.Caja)
            .ToListAsync(cancellationToken);
        return filas.Select(f => new VentasPorCaja(f.Caja, f.Cantidad, f.Total)).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, Comun.Dominio.Clientes.TotalesPuntos>> TotalesPuntosAsync(
        Guid? clienteId, DateTimeOffset? corte, DateTimeOffset? aviso, CancellationToken cancellationToken)
    {
        // Sin vencimiento, un instante anterior a cualquier documento: nada queda "antes del corte".
        var nunca = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var c = corte ?? nunca;
        var a = aviso ?? nunca;

        var ventas = await db.Ventas.AsNoTracking()
            .Where(v => v.ClienteId != null && (clienteId == null || v.ClienteId == clienteId) && (v.PuntosGanados != 0 || v.PuntosCanjeados != 0))
            .GroupBy(v => v.ClienteId!.Value)
            .Select(g => new
            {
                Id = g.Key,
                Ganados = g.Sum(v => v.PuntosGanados),
                Canjeados = g.Sum(v => v.PuntosCanjeados),
                Antes = g.Sum(v => v.Fecha < c ? v.PuntosGanados : 0),
                AntesAviso = g.Sum(v => v.Fecha < a ? v.PuntosGanados : 0),
            })
            .ToListAsync(cancellationToken);
        var abonos = await db.Abonos.AsNoTracking()
            .Where(x => (clienteId == null || x.ClienteId == clienteId) && x.PuntosGanados != 0)
            .GroupBy(x => x.ClienteId)
            .Select(g => new
            {
                Id = g.Key,
                Ganados = g.Sum(x => x.PuntosGanados),
                Antes = g.Sum(x => x.Fecha < c ? x.PuntosGanados : 0),
                AntesAviso = g.Sum(x => x.Fecha < a ? x.PuntosGanados : 0),
            })
            .ToListAsync(cancellationToken);
        var devoluciones = await db.Devoluciones.AsNoTracking()
            .Where(d => d.ClienteId != null && (clienteId == null || d.ClienteId == clienteId) && d.PuntosDescontados != 0)
            .GroupBy(d => d.ClienteId!.Value)
            .Select(g => new { Id = g.Key, Descontados = g.Sum(d => d.PuntosDescontados) })
            .ToListAsync(cancellationToken);

        var totales = new Dictionary<Guid, Comun.Dominio.Clientes.TotalesPuntos>();
        Comun.Dominio.Clientes.TotalesPuntos De(Guid id) => totales.GetValueOrDefault(id) ?? Comun.Dominio.Clientes.TotalesPuntos.Cero;
        foreach (var v in ventas)
        {
            var t = De(v.Id);
            totales[v.Id] = t with
            {
                Ganados = t.Ganados + v.Ganados, Canjeados = t.Canjeados + v.Canjeados,
                GanadosAntesDelCorte = t.GanadosAntesDelCorte + v.Antes, GanadosAntesDelAviso = t.GanadosAntesDelAviso + v.AntesAviso,
            };
        }

        foreach (var x in abonos)
        {
            var t = De(x.Id);
            totales[x.Id] = t with
            {
                Ganados = t.Ganados + x.Ganados,
                GanadosAntesDelCorte = t.GanadosAntesDelCorte + x.Antes, GanadosAntesDelAviso = t.GanadosAntesDelAviso + x.AntesAviso,
            };
        }

        foreach (var d in devoluciones)
        {
            var t = De(d.Id);
            totales[d.Id] = t with { Descontados = t.Descontados + d.Descontados };
        }

        return totales;
    }

    public async Task<IReadOnlyList<MovimientoPuntos>> ListarPuntosAsync(Guid clienteId, int maximo, CancellationToken cancellationToken)
    {
        var ventas = await db.Ventas.AsNoTracking()
            .Where(v => v.ClienteId == clienteId && (v.PuntosGanados != 0 || v.PuntosCanjeados != 0))
            .OrderByDescending(v => v.Fecha).Take(maximo)
            .Select(v => new { v.Fecha, v.CodigoCaja, v.NumeroCaja, v.Numero, v.PuntosGanados, v.PuntosCanjeados })
            .ToListAsync(cancellationToken);
        var devoluciones = await db.Devoluciones.AsNoTracking()
            .Where(d => d.ClienteId == clienteId && d.PuntosDescontados != 0)
            .OrderByDescending(d => d.Fecha).Take(maximo)
            .Select(d => new { d.Fecha, d.CodigoCaja, d.NumeroCaja, d.Numero, d.PuntosDescontados })
            .ToListAsync(cancellationToken);
        var abonos = await db.Abonos.AsNoTracking()
            .Where(a => a.ClienteId == clienteId && a.PuntosGanados != 0)
            .OrderByDescending(a => a.Fecha).Take(maximo)
            .Select(a => new { a.Fecha, a.CodigoCaja, a.NumeroCaja, a.Numero, a.PuntosGanados })
            .ToListAsync(cancellationToken);

        static string NumeroVenta(string? codigo, int caja, long numero) =>
            codigo is { Length: > 0 } c ? Venta.FormatearNumero(c, numero) : Venta.FormatearNumero(caja, numero);

        return ventas.Where(v => v.PuntosGanados != 0)
                .Select(v => new MovimientoPuntos(v.Fecha, "Ganó en la venta", NumeroVenta(v.CodigoCaja, v.NumeroCaja, v.Numero), v.PuntosGanados))
            .Concat(ventas.Where(v => v.PuntosCanjeados != 0)
                .Select(v => new MovimientoPuntos(v.Fecha, "Canjeó como pago", NumeroVenta(v.CodigoCaja, v.NumeroCaja, v.Numero), -v.PuntosCanjeados)))
            .Concat(devoluciones.Select(d => new MovimientoPuntos(d.Fecha, "Devolución",
                d.CodigoCaja is { Length: > 0 } c ? $"DEV-{c}-{d.Numero:D6}" : $"DEV-C{d.NumeroCaja}-{d.Numero:D6}", -d.PuntosDescontados)))
            .Concat(abonos.Select(a => new MovimientoPuntos(a.Fecha, "Ganó con el abono",
                a.CodigoCaja is { Length: > 0 } c ? $"RI-{c}-{a.Numero:D6}" : $"RI-C{a.NumeroCaja}-{a.Numero:D6}", a.PuntosGanados)))
            .OrderByDescending(m => m.Fecha)
            .Take(maximo)
            .ToList();
    }

    public async Task<IReadOnlyList<Venta>> ListarRecientesAsync(int maximo, CancellationToken cancellationToken) =>
        await db.Ventas.AsNoTracking()
            .Include(v => v.Pagos)
            .OrderByDescending(v => v.Fecha)
            .Take(maximo)
            .ToListAsync(cancellationToken);
}

internal sealed class TurnoRepository(ConPOSDbContext db) : ITurnoRepository
{
    public Task<Turno?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Turnos.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<Turno?> ObtenerConCuadreAsync(Guid id, CancellationToken cancellationToken) =>
        db.Turnos.Include(t => t.CuadreMetodos).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public void Agregar(Turno turno) => db.Turnos.Add(turno);
}

internal sealed class MovimientoCajaRepository(ConPOSDbContext db) : IMovimientoCajaRepository
{
    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken) => db.MovimientosCaja.AnyAsync(m => m.Id == id, cancellationToken);

    public void Agregar(MovimientoCaja movimiento) => db.MovimientosCaja.Add(movimiento);
}

internal sealed class SincronizacionRepository(ConPOSDbContext db) : ISincronizacionRepository
{
    public async Task<UltimosNumerosCaja> UltimosNumerosAsync(string codigoCaja, CancellationToken cancellationToken) => new(
        await db.Ventas.Where(v => v.CodigoCaja == codigoCaja).MaxAsync(v => (long?)v.Numero, cancellationToken) ?? 0,
        await db.Abonos.Where(a => a.CodigoCaja == codigoCaja).MaxAsync(a => (long?)a.Numero, cancellationToken) ?? 0,
        await db.Cotizaciones.Where(c => c.CodigoCaja == codigoCaja).MaxAsync(c => (long?)c.Numero, cancellationToken) ?? 0,
        await db.Devoluciones.Where(d => d.CodigoCaja == codigoCaja).MaxAsync(d => (long?)d.Numero, cancellationToken) ?? 0,
        await db.Turnos.Where(t => t.CodigoCaja == codigoCaja).MaxAsync(t => (long?)t.Numero, cancellationToken) ?? 0,
        await db.Conduces.Where(c => c.CodigoCaja == codigoCaja).MaxAsync(c => (long?)c.Numero, cancellationToken) ?? 0);

    public async Task BloquearAsync(CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("BloquearAsync requiere una transacción (ITransaccion).");
        }

        await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({InterceptorAuditoria.CandadoVersiones})", cancellationToken);
    }

    public Task<OperacionRecibida?> ObtenerOperacionAsync(Guid id, CancellationToken cancellationToken) =>
        db.OperacionesRecibidas.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public Task<OperacionRecibida?> ObtenerOperacionParaActualizarAsync(Guid id, CancellationToken cancellationToken) =>
        db.OperacionesRecibidas.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public void AgregarOperacion(OperacionRecibida operacion) => db.OperacionesRecibidas.Add(operacion);

    public async Task<IReadOnlyList<T>> CambiosAsync<T>(long desde, int limite, CancellationToken cancellationToken) where T : EntidadSincronizable =>
        await db.Set<T>().AsNoTracking()
            .Where(e => e.ChangeVersion > desde)
            .OrderBy(e => e.ChangeVersion)
            .Take(limite)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Existencia>> CambiosExistenciasAsync(Guid almacenId, long desde, int limite, CancellationToken cancellationToken) =>
        await db.Existencias.AsNoTracking()
            .Where(e => e.AlmacenId == almacenId && e.ChangeVersion > desde)
            .OrderBy(e => e.ChangeVersion)
            .Take(limite)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OperacionRecibida>> ListarRechazadasAsync(int maximo, CancellationToken cancellationToken) =>
        await db.OperacionesRecibidas.AsNoTracking().Where(o => o.Estado == EstadoOperacionRecibida.Rechazada)
            .OrderByDescending(o => o.RecibidaEn).Take(maximo).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> ContarRechazadasAsync(CancellationToken cancellationToken) =>
        await db.OperacionesRecibidas.AsNoTracking()
            .Where(o => o.Estado == EstadoOperacionRecibida.Rechazada)
            .GroupBy(o => o.TerminalId)
            .Select(g => new { g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Cantidad, cancellationToken);

    public void DescartarCambios() => db.ChangeTracker.Clear();
}
