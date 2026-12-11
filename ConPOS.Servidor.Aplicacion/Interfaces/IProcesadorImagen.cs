namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>
/// Prepara la imagen que sube el panel: la decodifica, reduce su lado mayor a un máximo y la recodifica a un
/// formato liviano, para que pese poco y baje rápido a las cajas. Lo implementa la infraestructura.
/// </summary>
public interface IProcesadorImagen
{
    /// <summary>
    /// Reduce la imagen para que su lado mayor no pase de <paramref name="ladoMaximo"/> px (sin agrandarla) y la
    /// devuelve recodificada. Lanza <see cref="ConPOS.Comun.Dominio.Excepciones.DominioException"/> si el archivo no es una imagen válida.
    /// </summary>
    ImagenProcesada Redimensionar(byte[] original, int ladoMaximo);
}

/// <summary>Imagen ya lista para guardar: bytes, tipo de contenido y dimensiones finales.</summary>
public sealed record ImagenProcesada(byte[] Datos, string ContentType, int Ancho, int Alto);
