using ConPOS.Comun.Dominio.Correo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.Logging;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class CorreoService(
    IConfiguracionCorreoRepository configuraciones,
    IProtectorSecretos protector,
    ICorreoSaliente saliente,
    IUnidadDeTrabajo unidadDeTrabajo,
    ILogger<CorreoService> logger) : ICorreoService
{
    /// <summary>Tamaño máximo del adjunto (una factura en PDF pesa unas decenas de KB).</summary>
    public const int TamanoMaximo = 5 * 1024 * 1024;

    public async Task<ConfiguracionCorreoDto> ObtenerAsync(CancellationToken cancellationToken) =>
        Mapear(await configuraciones.ObtenerAsync(cancellationToken) ?? new ConfiguracionCorreo());

    public async Task<ConfiguracionCorreoDto> GuardarAsync(GuardarConfiguracionCorreoDto dto, CancellationToken cancellationToken)
    {
        var configuracion = await configuraciones.ObtenerAsync(cancellationToken);
        if (configuracion is null)
        {
            configuracion = new ConfiguracionCorreo();
            configuraciones.Agregar(configuracion);
        }

        var contrasena = string.IsNullOrEmpty(dto.NuevaContrasena) ? null : protector.Proteger(dto.NuevaContrasena);
        configuracion.Actualizar(dto.Servidor, dto.Puerto, dto.UsarSsl, dto.Usuario, contrasena, dto.Remitente, dto.NombreRemitente);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(configuracion);
    }

    public async Task EnviarPruebaAsync(string destino, CancellationToken cancellationToken) =>
        await saliente.EnviarAsync(await SmtpAsync(cancellationToken), new MensajeCorreo(Destino(destino), "Prueba de correo de ConPOS",
            "Este es un correo de prueba enviado desde el panel de ConPOS. Si lo recibió, la configuración del correo funciona."), cancellationToken);

    public async Task EnviarDocumentoAsync(EnviarDocumentoCorreoDto dto, CancellationToken cancellationToken)
    {
        var destino = Destino(dto.Destino);
        if (dto.Contenido.Length is 0 or > TamanoMaximo)
        {
            throw new DominioException("El documento está vacío o es demasiado grande para enviarlo por correo.");
        }

        if (!dto.NombreArchivo.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || !EsPdf(dto.Contenido))
        {
            throw new DominioException("Solo se envían documentos PDF.");
        }

        var nombre = Path.GetFileName(dto.NombreArchivo);
        await saliente.EnviarAsync(await SmtpAsync(cancellationToken), new MensajeCorreo(
            destino, Recortar(dto.Asunto, 150), Recortar(dto.Cuerpo, 2000), new AdjuntoCorreo(nombre, dto.Contenido, "application/pdf")), cancellationToken);
        logger.LogInformation("Correo con {Archivo} enviado a {Destino} (caja {Caja})", nombre, destino, dto.NumeroCaja);
    }

    private async Task<DatosSmtp> SmtpAsync(CancellationToken cancellationToken)
    {
        var c = await configuraciones.ObtenerAsync(cancellationToken);
        if (c is not { EstaConfigurada: true })
        {
            throw new DominioException("El correo no está configurado: complete el servidor de correo en el panel > Configuración.");
        }

        string? contrasena = null;
        if (c.ContrasenaProtegida is { } protegida)
        {
            contrasena = protector.Desproteger(protegida)
                ?? throw new DominioException("No se pudo leer la contraseña del correo guardada: escríbala de nuevo en el panel > Configuración.");
        }

        return new DatosSmtp(c.Servidor!, c.Puerto, c.UsarSsl, c.Usuario, contrasena, c.Remitente!, c.NombreRemitente);
    }

    private static string Destino(string? correo) =>
        ConfiguracionCorreo.EsCorreoValido(correo) ? correo!.Trim() : throw new DominioException($"\"{correo}\" no es un correo válido.");

    private static bool EsPdf(byte[] contenido) =>
        contenido.Length > 4 && contenido[0] == (byte)'%' && contenido[1] == (byte)'P' && contenido[2] == (byte)'D' && contenido[3] == (byte)'F';

    private static string Recortar(string? texto, int maximo) =>
        string.IsNullOrWhiteSpace(texto) ? string.Empty : texto.Length > maximo ? texto[..maximo] : texto;

    private static ConfiguracionCorreoDto Mapear(ConfiguracionCorreo c) =>
        new(c.Servidor, c.Puerto, c.UsarSsl, c.Usuario, c.ContrasenaProtegida is not null, c.Remitente, c.NombreRemitente, c.EstaConfigurada);
}
