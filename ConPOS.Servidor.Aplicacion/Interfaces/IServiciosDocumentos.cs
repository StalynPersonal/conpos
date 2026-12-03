using ConPOS.Comun.Dominio.Documentos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Comentarios/observaciones editables de los documentos (se escriben en el panel y salen impresos).</summary>
public interface IComentarioDocumentoService
{
    Task<string?> ObtenerAsync(TipoDocumento tipo, Guid documentoId, int secuencia, CancellationToken cancellationToken);

    /// <summary>Guarda el comentario. Un texto vacío lo deja en blanco (el documento no mostrará nada).</summary>
    Task GuardarAsync(TipoDocumento tipo, Guid documentoId, int secuencia, string? texto, CancellationToken cancellationToken);
}
