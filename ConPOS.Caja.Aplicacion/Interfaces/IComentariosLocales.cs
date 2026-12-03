using ConPOS.Comun.Dominio.Documentos;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>
/// Lee la observación/comentario de un documento (nota interna editada en el panel y replicada a la caja).
/// Se imprime en la representación del documento; nunca entra al XML del e-CF.
/// </summary>
public interface IComentariosLocales
{
    /// <summary>Devuelve el texto del comentario o <c>null</c> si no hay o está vacío.</summary>
    Task<string?> ObtenerAsync(TipoDocumento tipo, Guid documentoId, int secuencia, CancellationToken cancellationToken);
}
