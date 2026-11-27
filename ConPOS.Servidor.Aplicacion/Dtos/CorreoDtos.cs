namespace ConPOS.Servidor.Aplicacion.Dtos;

public sealed record DatosSmtp(string Servidor, int Puerto, bool UsarSsl, string? Usuario, string? Contrasena, string Remitente, string? NombreRemitente);

public sealed record AdjuntoCorreo(string Nombre, byte[] Contenido, string TipoContenido);

public sealed record MensajeCorreo(string Destino, string Asunto, string Cuerpo, AdjuntoCorreo? Adjunto = null);

public sealed record ConfiguracionCorreoDto(
    string? Servidor, int Puerto, bool UsarSsl, string? Usuario, bool TieneContrasena, string? Remitente, string? NombreRemitente, bool Configurada);

/// <param name="NuevaContrasena">Null o vacío: se deja la guardada.</param>
public sealed record GuardarConfiguracionCorreoDto(
    string? Servidor, int Puerto, bool UsarSsl, string? Usuario, string? NuevaContrasena, string? Remitente, string? NombreRemitente);

/// <summary>Un PDF que una caja (o el panel) envía a un cliente.</summary>
public sealed record EnviarDocumentoCorreoDto(string Destino, string Asunto, string Cuerpo, string NombreArchivo, byte[] Contenido, int? NumeroCaja = null);
