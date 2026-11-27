using System.Net;
using System.Net.Mail;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Infraestructura.Servicios;

/// <summary>Envío por SMTP (System.Net.Mail). Con <c>UsarSsl</c> usa STARTTLS (puerto 587) o SSL directo según el servidor.</summary>
internal sealed class CorreoSmtp : ICorreoSaliente
{
    public async Task EnviarAsync(DatosSmtp smtp, MensajeCorreo mensaje, CancellationToken cancellationToken)
    {
        using var cliente = new SmtpClient(smtp.Servidor, smtp.Puerto)
        {
            EnableSsl = smtp.UsarSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 60_000,
        };
        if (!string.IsNullOrWhiteSpace(smtp.Usuario))
        {
            cliente.Credentials = new NetworkCredential(smtp.Usuario, smtp.Contrasena);
        }

        using var correo = new MailMessage
        {
            From = new MailAddress(smtp.Remitente, smtp.NombreRemitente),
            Subject = mensaje.Asunto,
            Body = mensaje.Cuerpo,
            IsBodyHtml = false,
        };
        correo.To.Add(mensaje.Destino);
        if (mensaje.Adjunto is { } adjunto)
        {
            correo.Attachments.Add(new Attachment(new MemoryStream(adjunto.Contenido), adjunto.Nombre, adjunto.TipoContenido));
        }

        try
        {
            await cliente.SendMailAsync(correo, cancellationToken);
        }
        catch (SmtpException ex)
        {
            throw new Comun.Dominio.Excepciones.DominioException($"El servidor de correo rechazó el envío: {ex.Message}");
        }
    }
}
