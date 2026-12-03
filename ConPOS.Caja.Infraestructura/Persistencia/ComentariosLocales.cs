using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Comun.Dominio.Documentos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class ComentariosLocales(IDbContextFactory<CajaDbContext> fabrica) : IComentariosLocales
{
    public async Task<string?> ObtenerAsync(TipoDocumento tipo, Guid documentoId, int secuencia, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var texto = await db.ComentariosDocumento.AsNoTracking()
            .Where(c => c.Tipo == tipo && c.DocumentoId == documentoId && c.Secuencia == secuencia && !c.Eliminado)
            .Select(c => c.Texto)
            .FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }
}
