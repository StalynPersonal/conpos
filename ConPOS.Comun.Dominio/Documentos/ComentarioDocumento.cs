using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Documentos;

/// <summary>Tipo de documento al que pertenece un <see cref="ComentarioDocumento"/>.</summary>
public enum TipoDocumento
{
    Venta = 1,
    NotaCredito = 2,
    Cotizacion = 3,
    Conduce = 4,
    EntregaConduce = 5,
    Abono = 6,
    NotaDebito = 7,
    NotaCreditoSuplidor = 8,
    NotaDebitoSuplidor = 9,
}

/// <summary>
/// Comentario / observación editable de un documento (flujo nuevo): texto libre que se escribe en el panel y sale
/// impreso en el documento (si está vacío, no se muestra nada). Es una nota interna: NO forma parte del XML del e-CF.
/// Se identifica por el tipo de documento, su Id y una secuencia (para las entregas de un conduce; 0 en el resto).
/// Se replica a las cajas para que impriman el comentario en los documentos que ellas imprimen.
/// </summary>
public sealed class ComentarioDocumento : EntidadSincronizable
{
    private ComentarioDocumento() { }

    public ComentarioDocumento(Guid id, TipoDocumento tipo, Guid documentoId, int secuencia, string texto) : base(id)
    {
        Tipo = tipo;
        DocumentoId = documentoId;
        Secuencia = secuencia;
        Texto = Normalizar(texto);
    }

    public TipoDocumento Tipo { get; private set; }
    public Guid DocumentoId { get; private set; }
    public int Secuencia { get; private set; }
    public string Texto { get; private set; } = string.Empty;

    public void Actualizar(string texto) => Texto = Normalizar(texto);

    /// <summary>Lo usa la caja al guardar la copia recibida del servidor.</summary>
    public static ComentarioDocumento Replicar(Guid id, TipoDocumento tipo, Guid documentoId, int secuencia, string texto, long version, bool eliminado)
    {
        var comentario = new ComentarioDocumento(id, tipo, documentoId, secuencia, texto);
        comentario.EstablecerVersionReplicada(version, eliminado);
        return comentario;
    }

    private static string Normalizar(string texto)
    {
        var limpio = (texto ?? string.Empty).Trim();
        return limpio.Length > 500 ? limpio[..500] : limpio;
    }
}
