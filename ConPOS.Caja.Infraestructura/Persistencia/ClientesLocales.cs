using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// Clientes y cuentas por cobrar replicados del servidor. El saldo "conocido" suma lo que esta caja hizo y
/// el servidor todavía no reflejó: ventas a crédito sin cuenta replicada, y abonos y rebajas por
/// devolución que aún no se enviaron.
/// </summary>
internal sealed class ClientesLocales(IDbContextFactory<CajaDbContext> fabrica) : IClientesLocales
{
    public async Task<IReadOnlyList<ClienteCajaDto>> BuscarAsync(string? texto, int maximo, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var consulta = db.Clientes.AsNoTracking().Where(c => c.Activo && !c.Eliminado);
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var t = FuncionesSqlite.Plano(texto.Trim());
            var digitos = new string(t.Where(char.IsAsciiDigit).ToArray());
            consulta = consulta.Where(c => FuncionesSqlite.Plano(c.Nombre).Contains(t) || (digitos.Length > 0 && c.Documento != null && c.Documento.Contains(digitos)));
        }

        var clientes = await consulta.OrderBy(c => c.Nombre).Take(maximo).ToListAsync(cancellationToken);
        var resultado = new List<ClienteCajaDto>(clientes.Count);
        foreach (var cliente in clientes)
        {
            resultado.Add(await MapearAsync(db, cliente, cancellationToken));
        }

        return resultado;
    }

    public async Task<ClienteCajaDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        return cliente is null ? null : await MapearAsync(db, cliente, cancellationToken);
    }

    public async Task<IReadOnlyList<CuentaPendienteDto>> CuentasPendientesAsync(Guid clienteId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var aplicadoSinEnviar = await AplicadoSinEnviarAsync(db, clienteId, cancellationToken);

        var replicadas = await db.CuentasCobrar.AsNoTracking()
            .Where(c => c.ClienteId == clienteId && c.Estado == EstadoCuentaPorCobrar.Pendiente && !c.Eliminado)
            .ToListAsync(cancellationToken);
        var cuentas = replicadas
            .Select(c => new CuentaPendienteDto(c.Id, c.NumeroVenta, c.ENcf, c.Fecha, c.Vencimiento, c.Monto,
                Math.Max(0, c.Saldo - aplicadoSinEnviar.GetValueOrDefault(c.Id)), false, c.PorcentajePuntos))
            .ToList();

        // Ventas a crédito de esta caja que el servidor todavía no convirtió en cuenta por cobrar.
        foreach (var venta in await VentasCreditoSinCuentaAsync(db, clienteId, cancellationToken))
        {
            cuentas.Add(new CuentaPendienteDto(venta.Id, venta.NumeroTexto, venta.ENcf, venta.Fecha,
                venta.FechaLimitePago ?? DateOnly.FromDateTime(venta.Fecha.Date), venta.MontoCredito,
                Math.Max(0, venta.MontoCredito - aplicadoSinEnviar.GetValueOrDefault(venta.Id)), true, venta.PorcentajePuntos));
        }

        return cuentas.Where(c => c.Saldo > 0).OrderBy(c => c.Fecha).ToList();
    }

    private static async Task<ClienteCajaDto> MapearAsync(CajaDbContext db, Cliente c, CancellationToken cancellationToken)
    {
        var creditoLocal = (await VentasCreditoSinCuentaAsync(db, c.Id, cancellationToken)).Sum(v => v.MontoCredito);
        var abonosSinEnviar = await IdsSinEnviar(db, OperacionPendiente.Abono)
            .Join(db.Abonos.Where(a => a.ClienteId == c.Id), id => id, a => a.Id, (_, a) => a.Monto)
            .SumAsync(cancellationToken);
        var rebajasSinEnviar = await IdsSinEnviar(db, OperacionPendiente.Devolucion)
            .Join(db.Devoluciones.Where(d => d.ClienteId == c.Id && d.FormaReembolso == FormaReembolso.RebajaCredito), id => id, d => d.Id, (_, d) => d.Total)
            .SumAsync(cancellationToken);

        var conocido = Math.Max(0, c.Saldo + creditoLocal - abonosSinEnviar - rebajasSinEnviar);

        // Puntos: los del servidor más lo que ganó y canjeó en esta caja con ventas, abonos y devoluciones que aún no se enviaron.
        var puntosVentas = await IdsSinEnviar(db, OperacionPendiente.Venta)
            .Join(db.Ventas.Where(v => v.ClienteId == c.Id), id => id, v => v.Id, (_, v) => v.PuntosGanados - v.PuntosCanjeados)
            .SumAsync(cancellationToken);
        var puntosAbonos = await IdsSinEnviar(db, OperacionPendiente.Abono)
            .Join(db.Abonos.Where(a => a.ClienteId == c.Id), id => id, a => a.Id, (_, a) => a.PuntosGanados)
            .SumAsync(cancellationToken)
            - await IdsSinEnviar(db, OperacionPendiente.Devolucion)
                .Join(db.Devoluciones.Where(d => d.ClienteId == c.Id), id => id, d => d.Id, (_, d) => d.PuntosDescontados)
                .SumAsync(cancellationToken);

        // Por vencer: lo que avisó el servidor, sin pasar del saldo conocido (lo canjeado aquí gasta primero los más viejos).
        var puntos = Math.Max(0, c.Puntos + puntosVentas + puntosAbonos);
        var porVencer = Math.Max(0, c.PuntosPorVencer - await IdsSinEnviar(db, OperacionPendiente.Venta)
            .Join(db.Ventas.Where(v => v.ClienteId == c.Id), id => id, v => v.Id, (_, v) => v.PuntosCanjeados)
            .SumAsync(cancellationToken));
        return new ClienteCajaDto(c.Id, c.Nombre, c.Documento, c.TipoComprobante, c.ListaPrecioId, c.CreditoHabilitado, c.LimiteCredito,
            c.DiasCredito, c.Saldo, conocido, c.SaldoAFavor, puntos, Math.Min(porVencer, puntos));
    }

    private static async Task<List<Venta>> VentasCreditoSinCuentaAsync(CajaDbContext db, Guid clienteId, CancellationToken cancellationToken) =>
        await db.Ventas.AsNoTracking()
            .Where(v => v.ClienteId == clienteId && v.MontoCredito > 0 && !db.CuentasCobrar.Any(c => c.Id == v.Id))
            .ToListAsync(cancellationToken);

    private static async Task<Dictionary<Guid, decimal>> AplicadoSinEnviarAsync(CajaDbContext db, Guid clienteId, CancellationToken cancellationToken)
    {
        var filas = await IdsSinEnviar(db, OperacionPendiente.Abono)
            .Join(db.Abonos.Where(a => a.ClienteId == clienteId), id => id, a => a.Id, (_, a) => a.Id)
            .Join(db.Set<AplicacionAbono>(), id => id, ap => ap.AbonoId, (_, ap) => new { ap.CuentaId, ap.Monto })
            .ToListAsync(cancellationToken);
        return filas.GroupBy(f => f.CuentaId).ToDictionary(g => g.Key, g => g.Sum(f => f.Monto));
    }

    private static IQueryable<Guid> IdsSinEnviar(CajaDbContext db, string tipo) =>
        db.OperacionesPendientes.Where(o => o.Tipo == tipo && !o.Enviada && !o.Rechazada).Select(o => o.EntidadId);
}
