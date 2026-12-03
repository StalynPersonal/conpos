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
