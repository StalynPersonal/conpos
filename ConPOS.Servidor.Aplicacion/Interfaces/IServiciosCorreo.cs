using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Protege secretos que se guardan en la base (la contraseña del correo). Lo implementa la presentación.</summary>
public interface IProtectorSecretos
{
    string Proteger(string texto);

    /// <summary>Null si no se puede leer (por ejemplo, la base se restauró en otro equipo).</summary>
    string? Desproteger(string protegido);
}

/// <summary>Envío real del correo (SMTP). Las pruebas lo reemplazan.</summary>
public interface ICorreoSaliente
{
    Task EnviarAsync(DatosSmtp smtp, MensajeCorreo mensaje, CancellationToken cancellationToken);
}

/// <summary>Correo saliente del servidor: configuración (panel) y envío de facturas en PDF pedido por las cajas.</summary>
public interface ICorreoService
{
    Task<ConfiguracionCorreoDto> ObtenerAsync(CancellationToken cancellationToken);
    Task<ConfiguracionCorreoDto> GuardarAsync(GuardarConfiguracionCorreoDto dto, CancellationToken cancellationToken);
    Task EnviarPruebaAsync(string destino, CancellationToken cancellationToken);
    Task EnviarDocumentoAsync(EnviarDocumentoCorreoDto dto, CancellationToken cancellationToken);
}
