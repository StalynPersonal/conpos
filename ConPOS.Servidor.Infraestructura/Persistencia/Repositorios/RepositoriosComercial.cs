using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class ClienteRepository(ConPOSDbContext db) : IClienteRepository
{
    public async Task<IReadOnlyList<Cliente>> ListarAsync(string? texto, int maximo, CancellationToken cancellationToken)
    {
        var consulta = db.Clientes.AsNoTracking().Where(c => !c.Eliminado);
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var t = texto.Trim().ToLower();
            var digitos = new string(t.Where(char.IsAsciiDigit).ToArray());
            consulta = consulta.Where(c => c.Nombre.ToLower().Contains(t) || (digitos.Length > 0 && c.Documento != null && c.Documento.Contains(digitos)));
        }

        return await consulta.OrderBy(c => c.Nombre).Take(maximo).ToListAsync(cancellationToken);
    }

    public Task<Cliente?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Clientes.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Cliente?> ObtenerPorDocumentoAsync(string documento, CancellationToken cancellationToken) =>
        db.Clientes.FirstOrDefaultAsync(c => c.Documento == documento, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, (int Puntos, int PorVencer)>> PuntosGuardadosAsync(CancellationToken cancellationToken) =>
        (await db.Clientes.AsNoTracking().Where(c => c.Puntos != 0 || c.PuntosPorVencer != 0)
            .Select(c => new { c.Id, c.Puntos, c.PuntosPorVencer }).ToListAsync(cancellationToken))
            .ToDictionary(c => c.Id, c => (c.Puntos, c.PuntosPorVencer));

    public async Task<IReadOnlyDictionary<Guid, (string Nombre, string? Documento)>> NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Clientes.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Nombre, c.Documento }).ToListAsync(cancellationToken))
            .ToDictionary(c => c.Id, c => (c.Nombre, c.Documento));

    public async Task<Guid?> ObtenerEquivalenciaAsync(Guid idEnCaja, CancellationToken cancellationToken) =>
        await db.EquivalenciasCliente.Where(e => e.Id == idEnCaja).Select(e => (Guid?)e.ClienteId).FirstOrDefaultAsync(cancellationToken);

    public void AgregarEquivalencia(EquivalenciaCliente equivalencia) => db.EquivalenciasCliente.Add(equivalencia);

    public void Agregar(Cliente cliente) => db.Clientes.Add(cliente);
}

internal sealed class CuentaPorCobrarRepository(ConPOSDbContext db) : ICuentaPorCobrarRepository
{
    public Task<CuentaPorCobrar?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.CuentasCobrar.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CuentaPorCobrar>> ListarPendientesAsync(Guid clienteId, CancellationToken cancellationToken) =>
        await db.CuentasCobrar
            .Where(c => c.ClienteId == clienteId && c.Estado == EstadoCuentaPorCobrar.Pendiente)
            .OrderBy(c => c.Fecha)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CuentaPorCobrar>> ListarTodasPendientesAsync(CancellationToken cancellationToken) =>
        await db.CuentasCobrar.AsNoTracking().Where(c => c.Estado == EstadoCuentaPorCobrar.Pendiente).ToListAsync(cancellationToken);

    public Task<decimal> SumarSaldoAsync(Guid clienteId, CancellationToken cancellationToken) =>
        db.CuentasCobrar.Where(c => c.ClienteId == clienteId && c.Estado == EstadoCuentaPorCobrar.Pendiente).SumAsync(c => c.Saldo, cancellationToken);

    public void Agregar(CuentaPorCobrar cuenta) => db.CuentasCobrar.Add(cuenta);
}

internal sealed class AbonoRepository(ConPOSDbContext db) : IAbonoRepository
{
    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken) => db.Abonos.AnyAsync(a => a.Id == id, cancellationToken);

    public void Agregar(Abono abono) => db.Abonos.Add(abono);

    public async Task<IReadOnlyList<Abono>> ListarAsync(Guid? clienteId, int maximo, CancellationToken cancellationToken) =>
        await db.Abonos.AsNoTracking().Include(a => a.Aplicaciones)
            .Where(a => clienteId == null || a.ClienteId == clienteId)
            .OrderByDescending(a => a.Fecha)
            .Take(maximo)
            .ToListAsync(cancellationToken);

    public async Task<Abono?> BuscarPorNumeroAsync(string numero, CancellationToken cancellationToken)
    {
        var partes = numero.Trim().ToUpperInvariant().Split('-');
        if (partes is not ["RI", var caja, var consecutivo] || !long.TryParse(consecutivo, out var n))
        {
            return null;
        }

        var consulta = db.Abonos.AsNoTracking().Include(a => a.Aplicaciones);
        return caja.StartsWith('C') && int.TryParse(caja[1..], out var numeroCaja)
            ? await consulta.FirstOrDefaultAsync(a => (a.CodigoCaja == null || a.CodigoCaja == "") && a.NumeroCaja == numeroCaja && a.Numero == n, cancellationToken)
            : await consulta.FirstOrDefaultAsync(a => a.CodigoCaja == caja && a.Numero == n, cancellationToken);
    }
}

internal sealed class CotizacionRepository(ConPOSDbContext db) : ICotizacionRepository
{
    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken) => db.Cotizaciones.AnyAsync(c => c.Id == id, cancellationToken);

    public Task<Cotizacion?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Cotizaciones.Include(c => c.Lineas).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Cotizacion?> ObtenerPorNumeroAsync(int numeroCaja, long numero, CancellationToken cancellationToken) =>
        db.Cotizaciones.AsNoTracking().Include(c => c.Lineas).FirstOrDefaultAsync(c => c.NumeroCaja == numeroCaja && c.Numero == numero, cancellationToken);

    public Task<Cotizacion?> ObtenerPorCodigoCajaAsync(string codigoCaja, long numero, CancellationToken cancellationToken) =>
        db.Cotizaciones.AsNoTracking().Include(c => c.Lineas).FirstOrDefaultAsync(c => c.CodigoCaja == codigoCaja && c.Numero == numero, cancellationToken);

    public void Agregar(Cotizacion cotizacion) => db.Cotizaciones.Add(cotizacion);

    public async Task<IReadOnlyList<Cotizacion>> ListarAsync(int maximo, CancellationToken cancellationToken) =>
        await db.Cotizaciones.AsNoTracking().OrderByDescending(c => c.Fecha).Take(maximo).ToListAsync(cancellationToken);
}

internal sealed class NotaDebitoRepository(ConPOSDbContext db) : INotaDebitoRepository
{
    public async Task<long> SiguienteNumeroAsync(CancellationToken cancellationToken) =>
        (await db.NotasDebito.MaxAsync(n => (long?)n.Numero, cancellationToken) ?? 0) + 1;

    public void Agregar(NotaDebito nota) => db.NotasDebito.Add(nota);

    public async Task<IReadOnlyList<NotaDebito>> ListarAsync(int maximo, CancellationToken cancellationToken) =>
        await db.NotasDebito.AsNoTracking().OrderByDescending(n => n.Numero).Take(maximo).ToListAsync(cancellationToken);

    public Task<NotaDebito?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.NotasDebito.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, cancellationToken);

    public async Task<IReadOnlyList<NotaDebito>> ListarPorFechaAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        await db.NotasDebito.AsNoTracking().Where(n => n.Fecha >= desde && n.Fecha < hasta).OrderBy(n => n.Fecha).ToListAsync(cancellationToken);
}

internal sealed class DevolucionRepository(ConPOSDbContext db) : IDevolucionRepository
{
    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken) => db.Devoluciones.AnyAsync(d => d.Id == id, cancellationToken);

    public Task<bool> ExisteENcfAsync(string encf, CancellationToken cancellationToken) => db.Devoluciones.AnyAsync(d => d.ENcf == encf, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, DevueltoLinea>> DevueltoPorVentaAsync(Guid ventaId, CancellationToken cancellationToken)
    {
        var filas = await db.Devoluciones.AsNoTracking()
            .Where(d => d.VentaId == ventaId)
            .SelectMany(d => d.Lineas)
            .GroupBy(l => l.LineaVentaId)
            .Select(g => new { g.Key, Cantidad = g.Sum(l => l.Cantidad), Total = g.Sum(l => l.Total) })
            .ToListAsync(cancellationToken);
        return filas.ToDictionary(f => f.Key, f => new DevueltoLinea(f.Cantidad, f.Total));
    }

    public void Agregar(Devolucion devolucion) => db.Devoluciones.Add(devolucion);

    public Task<Devolucion?> ObtenerPorENcfAsync(string encf, CancellationToken cancellationToken) =>
        db.Devoluciones.AsNoTracking().FirstOrDefaultAsync(d => d.ENcf == encf, cancellationToken);

    public async Task<Devolucion?> BuscarConLineasAsync(string texto, CancellationToken cancellationToken)
    {
        var t = texto.Trim().ToUpperInvariant();
        var consulta = db.Devoluciones.AsNoTracking().Include(d => d.Lineas);
        if (t.StartsWith('E'))
        {
            return await consulta.FirstOrDefaultAsync(d => d.ENcf == t, cancellationToken);
        }

        // DEV-{códigoSucursalYCaja}-{consecutivo} o el formato anterior DEV-C{nºcaja}-{consecutivo}.
        var partes = t.Split('-');
        if (partes is not ["DEV", var caja, var numeroTexto] || !long.TryParse(numeroTexto, out var numero))
        {
            return null;
        }

        return caja.StartsWith('C') && int.TryParse(caja[1..], out var numeroCaja)
            ? await consulta.FirstOrDefaultAsync(d => d.CodigoCaja == null && d.NumeroCaja == numeroCaja && d.Numero == numero, cancellationToken)
            : await consulta.FirstOrDefaultAsync(d => d.CodigoCaja == caja && d.Numero == numero, cancellationToken);
    }

    public async Task<IReadOnlyList<Devolucion>> ListarAsync(int maximo, CancellationToken cancellationToken) =>
        await db.Devoluciones.AsNoTracking().OrderByDescending(d => d.Fecha).Take(maximo).ToListAsync(cancellationToken);

    public Task<Devolucion?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Devoluciones.AsNoTracking().Include(d => d.Lineas).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
}

internal sealed class ConduceRepository(ConPOSDbContext db) : IConduceRepository
{
    public Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken) => db.Conduces.AnyAsync(c => c.Id == id, cancellationToken);

    public Task<Conduce?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Conduces.Include(c => c.Lineas).Include(c => c.Entregas).Include(c => c.Movimientos).AsSplitQuery().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Agregar(Conduce conduce) => db.Conduces.Add(conduce);

    public async Task<long> SiguienteNumeroAsync(string? codigoCaja, CancellationToken cancellationToken) =>
        (await db.Conduces.Where(c => c.CodigoCaja == codigoCaja).MaxAsync(c => (long?)c.Numero, cancellationToken) ?? 0) + 1;

    public async Task<IReadOnlyList<Conduce>> ListarAsync(bool soloPendientes, int maximo, CancellationToken cancellationToken) =>
        await db.Conduces.AsNoTracking().Include(c => c.Lineas).Include(c => c.Entregas).Include(c => c.Movimientos).AsSplitQuery()
            .Where(c => !soloPendientes || c.Estado != EstadoConduce.Cerrado)
            .OrderBy(c => c.Fecha)
            .Take(maximo)
            .ToListAsync(cancellationToken);
}
