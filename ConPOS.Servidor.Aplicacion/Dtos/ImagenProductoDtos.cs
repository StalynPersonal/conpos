namespace ConPOS.Servidor.Aplicacion.Dtos;

/// <summary>Imagen de un producto (para mostrarla y gestionarla en el panel).</summary>
public sealed record ImagenProductoDto(Guid ProductoId, byte[] Datos, string ContentType, int Ancho, int Alto);
