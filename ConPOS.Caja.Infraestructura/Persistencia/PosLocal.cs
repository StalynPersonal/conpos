using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// Punto de venta en SQLite. Las escrituras se serializan (una caja = un proceso) y cada operación
/// se guarda en una transacción junto con su operación pendiente para el servidor (outbox).
/// </summary>
internal sealed class PosLocal(IDbContextFactory<CajaDbContext> fabrica) : IPosLocal
{
    private static readonly SemaphoreSlim Escritura = new(1, 1);

    public async Task<Turno?> ObtenerTurnoAbiertoAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Turnos.AsNoTracking().FirstOrDefaultAsync(t => t.Estado == EstadoTurno.Abierto, cancellationToken);
    }

    public async Task<Turno?> ObtenerTurnoAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Turnos.AsNoTracking().FirstOrDefaultAsync(t => t.Id == turnoId, cancellationToken);
    }

    public Task GuardarAperturaAsync(Turno turno, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            if (await db.Turnos.AnyAsync(t => t.Estado == EstadoTurno.Abierto, cancellationToken))
            {
                throw new DominioException("La caja ya tiene un turno abierto.");
            }

            db.Turnos.Add(turno);
            await AgregarOperacionAsync(db, OperacionPendiente.TurnoAbierto, turno.Id, turno.AbiertoEn, cancellationToken);
            return turno;
        }, cancellationToken);

    public Task GuardarMovimientoCajaAsync(MovimientoCaja movimiento, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            db.MovimientosCaja.Add(movimiento);
            await AgregarOperacionAsync(db, OperacionPendiente.MovimientoCaja, movimiento.Id, movimiento.Fecha, cancellationToken);
            return movimiento;
        }, cancellationToken);

    public Task<Venta> GuardarVentaAsync(Func<long, Venta> crear, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var configuracion = await db.Configuracion.AsNoTracking().FirstOrDefaultAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken)
                ?? throw new DominioException("La caja no está registrada.");

            var ultimo = await db.Ventas.Where(v => v.TerminalId == configuracion.TerminalId).MaxAsync(v => (long?)v.Numero, cancellationToken) ?? 0;
            var venta = crear(ultimo + 1);

            // El e-NCF sale del bloque asignado a esta caja en la misma transacción: si algo falla, el
            // número no se consume; si se confirma, no se vuelve a usar (ADR 0010).
            var (encf, vence) = await SecuenciasLocales.TomarAsync(db, venta.TipoComprobante, HoraDominicana.Fecha(venta.Fecha), cancellationToken);
            venta.AsignarENcf(encf, vence);
            db.Ventas.Add(venta);

            // Salida de inventario por línea. El Id del movimiento es el de la línea: así el servidor
            // no lo duplica si la sincronización lo reenvía (ADR 0007).
            foreach (var linea in venta.Lineas)
            {
                db.MovimientosInventario.Add(new MovimientoInventarioLocal
                {
                    Id = linea.Id,
                    ProductoId = linea.ProductoId,
                    AlmacenId = configuracion.AlmacenId,
                    Tipo = TipoMovimiento.Venta,
                    Cantidad = linea.CantidadBase,
                    Referencia = $"Venta {venta.NumeroTexto}",
                    Usuario = venta.Usuario,
                    Fecha = venta.Fecha,
                });
            }

            await AgregarOperacionAsync(db, OperacionPendiente.Venta, venta.Id, venta.Fecha, cancellationToken);
            return venta;
        }, cancellationToken);

    public async Task<CuadreTurno> CalcularCuadreAsync(Turno turno, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var ventas = db.Ventas.Where(v => v.TurnoId == turno.Id);

        var cantidad = await ventas.CountAsync(cancellationToken);
        var total = await ventas.SumAsync(v => v.Total, cancellationToken);
        var cambio = await ventas.SumAsync(v => v.Cambio, cancellationToken);

        var pagos = await db.PagosVenta
            .Where(p => ventas.Any(v => v.Id == p.VentaId))
            .GroupBy(p => p.Metodo)
            .Select(g => new { Metodo = g.Key, Cantidad = g.Count(), Monto = g.Sum(p => p.Monto) })
            .ToListAsync(cancellationToken);

        var movimientos = await db.MovimientosCaja.AsNoTracking()
            .Where(m => m.TurnoId == turno.Id)
            .Select(m => new { m.Tipo, m.Monto })
            .ToListAsync(cancellationToken);

        return CuadreTurno.Calcular(
            turno.FondoInicial, cantidad, total,
            pagos.Select(p => new CobroPorMetodo(p.Metodo, p.Cantidad, p.Monto)).ToList(),
            cambio,
            movimientos.Select(m => (m.Tipo, m.Monto)).ToList());
    }

    public async Task<IReadOnlyList<MovimientoCajaDto>> ListarMovimientosCajaAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.MovimientosCaja.AsNoTracking()
            .Where(m => m.TurnoId == turnoId)
            .OrderBy(m => m.Fecha)
            .Select(m => new MovimientoCajaDto(m.Id, m.Tipo, m.Monto, m.Motivo, m.Usuario, m.AutorizadoPor, m.Fecha))
            .ToListAsync(cancellationToken);
    }

    public Task<Turno> CerrarTurnoAsync(Guid turnoId, Action<Turno> cerrar, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var turno = await db.Turnos.FirstOrDefaultAsync(t => t.Id == turnoId, cancellationToken)
                ?? throw new DominioException("El turno no existe.");

            cerrar(turno);
            await AgregarOperacionAsync(db, OperacionPendiente.TurnoCerrado, turno.Id, turno.CerradoEn!.Value, cancellationToken);
            return turno;
        }, cancellationToken);

    public async Task<IReadOnlyList<VentaResumenDto>> ListarVentasAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var ventas = await db.Ventas.AsNoTracking()
            .Include(v => v.Pagos)
            .Where(v => v.TurnoId == turnoId)
            .OrderByDescending(v => v.Numero)
            .ToListAsync(cancellationToken);

        return ventas.Select(v => new VentaResumenDto(
            v.Id, v.NumeroTexto, v.Fecha, v.ClienteNombre, v.TipoComprobante, v.Total,
            string.Join(" + ", v.Pagos.Select(p => MetodosPago.Nombre(p.Metodo)).Distinct()))).ToList();
    }

    public async Task<Venta?> ObtenerVentaAsync(Guid ventaId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Ventas.AsNoTracking()
            .Include(v => v.Lineas)
            .Include(v => v.Pagos)
            .AsSplitQuery()
            .FirstOrDefaultAsync(v => v.Id == ventaId, cancellationToken);
    }

    public async Task<MovimientoCaja?> ObtenerMovimientoCajaAsync(Guid movimientoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.MovimientosCaja.AsNoTracking().FirstOrDefaultAsync(m => m.Id == movimientoId, cancellationToken);
    }

    public async Task<int> ContarOperacionesPendientesAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.OperacionesPendientes.CountAsync(o => !o.Enviada && !o.Rechazada, cancellationToken);
    }

    private async Task<T> EscribirAsync<T>(Func<CajaDbContext, Task<T>> operacion, CancellationToken cancellationToken)
    {
        await Escritura.WaitAsync(cancellationToken);
        try
        {
            await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
            await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
            var resultado = await operacion(db);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return resultado;
        }
        finally
        {
            Escritura.Release();
        }
    }

    private static async Task AgregarOperacionAsync(CajaDbContext db, string tipo, Guid entidadId, DateTimeOffset fecha, CancellationToken cancellationToken)
    {
        var ultima = await db.OperacionesPendientes.MaxAsync(o => (long?)o.Secuencia, cancellationToken) ?? 0;
        db.OperacionesPendientes.Add(new OperacionPendiente { Secuencia = ultima + 1, Tipo = tipo, EntidadId = entidadId, Fecha = fecha });
    }
}
