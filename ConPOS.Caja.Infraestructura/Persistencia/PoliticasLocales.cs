using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Comun.Dominio.Documentos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class PoliticasLocales(IDbContextFactory<CajaDbContext> fabrica) : IPoliticasLocales
{
    public async Task<string?> ObtenerAsync(TipoDocumento tipo, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var texto = await db.PoliticasDocumento.AsNoTracking()
            .Where(p => p.Tipo == tipo && !p.Eliminado)
            .Select(p => p.Texto)
            .FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }
}
