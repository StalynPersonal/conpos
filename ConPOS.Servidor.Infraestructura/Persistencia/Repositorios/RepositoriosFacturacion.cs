using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class FacturacionRepository(ConPOSDbContext db) : IFacturacionRepository
{
    private static readonly EstadoFiscal[] Finales = [EstadoFiscal.Aceptado, EstadoFiscal.AceptadoCondicional, EstadoFiscal.Rechazado];
    private static readonly EstadoFiscal[] Aceptados = [EstadoFiscal.Aceptado, EstadoFiscal.AceptadoCondicional];

    public Task<ComprobanteFiscal?> ObtenerPorENcfAsync(string encf, CancellationToken cancellationToken) =>
        db.ComprobantesFiscales.AsNoTracking().FirstOrDefaultAsync(c => c.ENcf == encf, cancellationToken);

    public Task<ComprobanteFiscal?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        db.ComprobantesFiscales.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Agregar(ComprobanteFiscal comprobante) => db.ComprobantesFiscales.Add(comprobante);

    public async Task<IReadOnlyList<ComprobanteFiscal>> ListarDeCajaAsync(Guid terminalId, IReadOnlyCollection<string> encfs, CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales.AsNoTracking()
            .Where(c => c.TerminalId == terminalId && encfs.Contains(c.ENcf))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ComprobanteFiscal>> ListarParaEnviarAsync(DateTimeOffset ahora, int maximo, CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales
            .Where(c => (c.Estado == EstadoFiscal.PendienteEnvio || c.Estado == EstadoFiscal.ErrorComunicacion) && c.ProximoIntento <= ahora)
            .OrderBy(c => c.RecibidoEn)
            .Take(maximo)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ComprobanteFiscal>> ListarParaConsultarAsync(DateTimeOffset ahora, int maximo, CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales
            .Where(c => c.Estado == EstadoFiscal.EnProceso && c.ProximoIntento <= ahora)
            .OrderBy(c => c.ProximoIntento)
            .Take(maximo)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ComprobanteFiscal>> ListarAsync(EstadoFiscal? estado, int maximo, CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales.AsNoTracking()
            .Where(c => estado == null || c.Estado == estado)
            .OrderByDescending(c => c.FechaFirma)
            .Take(maximo)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ComprobanteFiscal>> ListarParaArchivarAsync(int maximo, CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales
            .Where(c => Aceptados.Contains(c.Estado) && c.ExportadoEn == null)
            .OrderBy(c => c.FechaFirma)
            .Take(maximo)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ComprobanteFiscal>> ListarAceptadosPorFechaAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales.AsNoTracking()
            .Where(c => Aceptados.Contains(c.Estado) && c.FechaFirma >= desde && c.FechaFirma <= hasta)
            .OrderBy(c => c.FechaFirma)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<EstadoFiscal, int>> ContarPorEstadoAsync(CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales.AsNoTracking()
            .GroupBy(c => c.Estado)
            .Select(g => new { g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Cantidad, cancellationToken);

    public async Task<DateTimeOffset?> PendienteMasAntiguoAsync(CancellationToken cancellationToken) =>
        await db.ComprobantesFiscales.AsNoTracking()
            .Where(c => !Finales.Contains(c.Estado))
            .MinAsync(c => (DateTimeOffset?)c.RecibidoEn, cancellationToken);

    public Task<ConfiguracionFiscal?> ObtenerConfiguracionAsync(CancellationToken cancellationToken) =>
        db.ConfiguracionesFiscales.OrderBy(c => c.CreadoEn).FirstOrDefaultAsync(cancellationToken);

    public void AgregarConfiguracion(ConfiguracionFiscal configuracion) => db.ConfiguracionesFiscales.Add(configuracion);

    public void AgregarAnulacion(AnulacionSecuencia anulacion) => db.AnulacionesSecuencia.Add(anulacion);

    public async Task<IReadOnlyList<AnulacionSecuencia>> ListarAnulacionesAsync(CancellationToken cancellationToken) =>
        await db.AnulacionesSecuencia.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AnulacionSecuencia>> ListarAnulacionesParaEnviarAsync(DateTimeOffset ahora, CancellationToken cancellationToken) =>
        await db.AnulacionesSecuencia
            .Where(a => (a.Estado == EstadoAnulacion.Pendiente || a.Estado == EstadoAnulacion.ErrorComunicacion) && a.ProximoIntento <= ahora)
            .OrderBy(a => a.SolicitadaEn)
            .ToListAsync(cancellationToken);
}
