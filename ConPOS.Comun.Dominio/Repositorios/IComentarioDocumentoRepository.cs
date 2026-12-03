using ConPOS.Comun.Dominio.Documentos;

namespace ConPOS.Comun.Dominio.Repositorios;

public interface IComentarioDocumentoRepository
{
    Task<ComentarioDocumento?> ObtenerAsync(TipoDocumento tipo, Guid documentoId, int secuencia, CancellationToken cancellationToken);
    void Agregar(ComentarioDocumento comentario);
}
