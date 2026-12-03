using ConPOS.Comun.Dominio.Documentos;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>
/// Lee la política fija de un tipo de documento (texto de empresa editado en el panel y replicado a la caja).
/// Sale impresa igual en todos los documentos de ese tipo; nunca entra al XML del e-CF.
/// </summary>
public interface IPoliticasLocales
{
    /// <summary>Devuelve el texto de la política del tipo o <c>null</c> si no hay o está vacío.</summary>
    Task<string?> ObtenerAsync(TipoDocumento tipo, CancellationToken cancellationToken);
}
