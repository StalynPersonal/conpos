using ConPOS.Comun.Dominio.Documentos;

namespace ConPOS.Comun.Dominio.Repositorios;

public interface IPoliticaDocumentoRepository
{
    Task<IReadOnlyList<PoliticaDocumento>> ListarAsync(CancellationToken cancellationToken);
    Task<PoliticaDocumento?> ObtenerAsync(TipoDocumento tipo, CancellationToken cancellationToken);
    void Agregar(PoliticaDocumento politica);
}
