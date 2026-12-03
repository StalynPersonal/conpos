using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class ComentarioDocumentoRepository(ConPOSDbContext db) : IComentarioDocumentoRepository
{
    public Task<ComentarioDocumento?> ObtenerAsync(TipoDocumento tipo, Guid documentoId, int secuencia, CancellationToken cancellationToken) =>
        db.ComentariosDocumento.FirstOrDefaultAsync(
            c => c.Tipo == tipo && c.DocumentoId == documentoId && c.Secuencia == secuencia && !c.Eliminado, cancellationToken);

    public void Agregar(ComentarioDocumento comentario) => db.ComentariosDocumento.Add(comentario);
}

internal sealed class PoliticaDocumentoRepository(ConPOSDbContext db) : IPoliticaDocumentoRepository
{
    public async Task<IReadOnlyList<PoliticaDocumento>> ListarAsync(CancellationToken cancellationToken) =>
        await db.PoliticasDocumento.Where(p => !p.Eliminado).ToListAsync(cancellationToken);

    public Task<PoliticaDocumento?> ObtenerAsync(TipoDocumento tipo, CancellationToken cancellationToken) =>
        db.PoliticasDocumento.FirstOrDefaultAsync(p => p.Tipo == tipo && !p.Eliminado, cancellationToken);

    public void Agregar(PoliticaDocumento politica) => db.PoliticasDocumento.Add(politica);
}
