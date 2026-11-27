namespace ConPOS.Comun.Contratos.Sistema;

/// <summary>POST /api/correo/documento — la caja pide al servidor enviar un PDF (factura) a un cliente.</summary>
public sealed record EnviarCorreoRequest(string Destino, string Asunto, string Cuerpo, string NombreArchivo, string ContenidoBase64);
