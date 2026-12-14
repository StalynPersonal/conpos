using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class SecuenciaRepository(ConPOSDbContext db) : ISecuenciaRepository
{
    public async Task<IReadOnlyList<RangoSecuencia>> ListarRangosAsync(CancellationToken cancellationToken) =>
        await db.RangosSecuencia.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RangoSecuencia>> ListarRangosAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken) =>
        await db.RangosSecuencia.AsNoTracking().Where(r => r.Tipo == tipo).ToListAsync(cancellationToken);

    public Task<RangoSecuencia?> ObtenerRangoAsync(Guid id, CancellationToken cancellationToken) =>
        db.RangosSecuencia.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RangoSecuencia>> BloquearRangosLibresAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("BloquearRangosLibresAsync requiere una transacción (ITransaccion).");
        }

        // Bloqueo de fila: otra caja que pida el mismo tipo espera al COMMIT y lee el SiguienteLibre ya avanzado.
        var codigo = (int)tipo;
        return await db.RangosSecuencia
            .FromSql($"SELECT * FROM rangos_secuencia WHERE tipo = {codigo} AND siguiente_libre <= hasta ORDER BY vencimiento, desde FOR UPDATE")
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RangoSecuencia>> BloquearRangosAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("BloquearRangosAsync requiere una transacción (ITransaccion).");
        }

        var codigo = (int)tipo;
        return await db.RangosSecuencia
            .FromSql($"SELECT * FROM rangos_secuencia WHERE tipo = {codigo} ORDER BY vencimiento, desde FOR UPDATE")
            .ToListAsync(cancellationToken);
    }

    public void AgregarRango(RangoSecuencia rango) => db.RangosSecuencia.Add(rango);

    public void EliminarRango(RangoSecuencia rango) => db.RangosSecuencia.Remove(rango);

    public Task<AsignacionSecuencia?> ObtenerAsignacionAsync(Guid id, CancellationToken cancellationToken) =>
        db.AsignacionesSecuencia.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<AsignacionSecuencia?> ObtenerAsignacionPorSolicitudAsync(Guid solicitudId, CancellationToken cancellationToken) =>
        db.AsignacionesSecuencia.FirstOrDefaultAsync(a => a.SolicitudId == solicitudId, cancellationToken);

    public Task<AsignacionSecuencia?> ObtenerAsignacionQueContieneAsync(
        Guid terminalId, TipoComprobanteFiscal tipo, long secuencia, CancellationToken cancellationToken) =>
        db.AsignacionesSecuencia.FirstOrDefaultAsync(
            a => a.TerminalId == terminalId && a.Tipo == tipo && a.Desde <= secuencia && a.Hasta >= secuencia, cancellationToken);

    public async Task<IReadOnlyList<AsignacionSecuencia>> ListarAsignacionesAsync(CancellationToken cancellationToken) =>
        await db.AsignacionesSecuencia.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AsignacionSecuencia>> ListarAsignacionesDeCajaAsync(Guid terminalId, CancellationToken cancellationToken) =>
        await db.AsignacionesSecuencia.Where(a => a.TerminalId == terminalId).OrderBy(a => a.Tipo).ThenBy(a => a.Desde).ToListAsync(cancellationToken);

    public void AgregarAsignacion(AsignacionSecuencia asignacion) => db.AsignacionesSecuencia.Add(asignacion);

    public void EliminarAsignacion(AsignacionSecuencia asignacion) => db.AsignacionesSecuencia.Remove(asignacion);

    public async Task<IReadOnlyList<ParametroSecuencia>> ListarParametrosAsync(CancellationToken cancellationToken) =>
        await db.ParametrosSecuencia.AsNoTracking().ToListAsync(cancellationToken);

    public Task<ParametroSecuencia?> ObtenerParametroAsync(TipoComprobanteFiscal tipo, Guid? terminalId, CancellationToken cancellationToken) =>
        db.ParametrosSecuencia.FirstOrDefaultAsync(p => p.Tipo == tipo && p.TerminalId == terminalId, cancellationToken);

    public void AgregarParametro(ParametroSecuencia parametro) => db.ParametrosSecuencia.Add(parametro);

    public void EliminarParametro(ParametroSecuencia parametro) => db.ParametrosSecuencia.Remove(parametro);
}
