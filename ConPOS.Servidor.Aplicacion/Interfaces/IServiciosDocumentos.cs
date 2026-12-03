using ConPOS.Comun.Dominio.Documentos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Comentarios/observaciones editables de los documentos (se escriben en el panel y salen impresos).</summary>
public interface IComentarioDocumentoService
{
    Task<string?> ObtenerAsync(TipoDocumento tipo, Guid documentoId, int secuencia, CancellationToken cancellationToken);

    /// <summary>Guarda el comentario. Un texto vacío lo deja en blanco (el documento no mostrará nada).</summary>
    Task GuardarAsync(TipoDocumento tipo, Guid documentoId, int secuencia, string? texto, CancellationToken cancellationToken);
}

/// <summary>Texto de política fija de un tipo de documento (vacío = ese tipo no imprime política).</summary>
public sealed record PoliticaDocumentoDto(TipoDocumento Tipo, string Texto);

/// <summary>
/// Políticas fijas por tipo de documento: un texto de empresa (p. ej. condiciones de devolución) que sale impreso
/// en todos los documentos de ese tipo. Lo edita un administrativo con permiso y se replica a las cajas.
/// </summary>
public interface IPoliticaDocumentoService
{
    /// <summary>Devuelve los tipos de documento que imprimimos con su texto actual (vacío si no tiene política).</summary>
    Task<IReadOnlyList<PoliticaDocumentoDto>> ListarAsync(CancellationToken cancellationToken);

    /// <summary>Texto de la política de un tipo, o <c>null</c> si no hay o está vacío.</summary>
    Task<string?> ObtenerAsync(TipoDocumento tipo, CancellationToken cancellationToken);

    /// <summary>Guarda el texto de cada tipo recibido. Un texto vacío deja la política en blanco.</summary>
    Task GuardarAsync(IReadOnlyList<PoliticaDocumentoDto> politicas, CancellationToken cancellationToken);
}
