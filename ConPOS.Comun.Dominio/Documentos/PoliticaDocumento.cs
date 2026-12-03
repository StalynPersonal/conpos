using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Documentos;

/// <summary>
/// Política fija de la empresa para un tipo de documento (p. ej. "No se aceptan devoluciones después de 30 días").
/// La edita un administrativo con permiso en el panel y sale impresa en TODOS los documentos de ese tipo (si está
/// vacía, no se muestra nada). Es un texto fijo por tipo, distinto de la nota puntual de un documento concreto
/// (<see cref="ComentarioDocumento"/>). Se replica a las cajas para que la impriman. NO forma parte del XML del e-CF.
/// </summary>
public sealed class PoliticaDocumento : EntidadSincronizable
{
    public const int LargoMaximo = 1000;

    private PoliticaDocumento() { }

    public PoliticaDocumento(Guid id, TipoDocumento tipo, string texto) : base(id)
    {
        Tipo = tipo;
        Texto = Normalizar(texto);
    }

    public TipoDocumento Tipo { get; private set; }
    public string Texto { get; private set; } = string.Empty;

    public void Actualizar(string texto) => Texto = Normalizar(texto);

    /// <summary>Lo usa la caja al guardar la copia recibida del servidor.</summary>
    public static PoliticaDocumento Replicar(Guid id, TipoDocumento tipo, string texto, long version, bool eliminado)
    {
        var politica = new PoliticaDocumento(id, tipo, texto);
        politica.EstablecerVersionReplicada(version, eliminado);
        return politica;
    }

    private static string Normalizar(string texto)
    {
        var limpio = (texto ?? string.Empty).Trim();
        return limpio.Length > LargoMaximo ? limpio[..LargoMaximo] : limpio;
    }
}
