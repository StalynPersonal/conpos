using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Servidor.Aplicacion.Dtos;

// ---------- Caja → servidor ----------

public sealed record ComprobanteEntranteDto(
    Guid VentaId,
    string ENcf,
    TipoComprobanteFiscal Tipo,
    bool EsResumen,
    string Xml,
    string? XmlResumen,
    string CodigoSeguridad,
    DateTimeOffset FechaFirma);

public static class EstadosRecepcionComprobante
{
    public const string Recibido = "Recibido";
    public const string YaRecibido = "YaRecibido";
    public const string Rechazado = "Rechazado";
}

public sealed record ResultadoComprobanteDto(string ENcf, string Estado, string? Error);

public sealed record EstadoComprobanteDto(string ENcf, EstadoFiscal Estado, string? Mensajes);

public sealed record EstadosCajaDto(AmbienteDgii Ambiente, IReadOnlyList<EstadoComprobanteDto> Estados);

// ---------- Panel ----------

public sealed record ComprobanteResumenDto(
    Guid Id,
    string ENcf,
    TipoComprobanteFiscal Tipo,
    int NumeroCaja,
    DateTimeOffset FechaFirma,
    decimal MontoTotal,
    string? RncComprador,
    bool EsResumen,
    EstadoFiscal Estado,
    string? TrackId,
    int Intentos,
    DateTimeOffset ProximoIntento,
    string? Mensajes,
    Guid? SucursalId = null,
    string Sucursal = "");

public sealed record ComprobanteDetalleDto(ComprobanteResumenDto Resumen, string CodigoSeguridad, string Xml, string? XmlResumen);

public sealed record ResumenFacturacionDto(
    IReadOnlyDictionary<EstadoFiscal, int> PorEstado,
    DateTimeOffset? PendienteMasAntiguo,
    ConfiguracionFiscalDto Configuracion,
    IReadOnlyList<AlertaSecuenciaDto> Alertas);

public sealed record ConfiguracionFiscalDto(AmbienteDgii Ambiente, string? HuellaCertificado, bool EnvioActivo, string? Certificado);

public sealed record GuardarConfiguracionFiscalDto(AmbienteDgii Ambiente, string? HuellaCertificado, bool EnvioActivo);

/// <param name="Almacen">Almacén de Windows donde está (equipo o usuario).</param>
public sealed record CertificadoDto(string Huella, string Sujeto, string Emisor, DateTimeOffset VenceEn, bool TieneClavePrivada, string Almacen)
{
    public string Descripcion => $"{Sujeto} · vence {VenceEn:dd/MM/yyyy}";
}

public sealed record AnulacionDto(
    Guid Id,
    TipoComprobanteFiscal Tipo,
    long Desde,
    long Hasta,
    long Cantidad,
    string Motivo,
    EstadoAnulacion Estado,
    DateTimeOffset SolicitadaEn,
    DateTimeOffset? ResueltaEn,
    string? Mensajes,
    int Intentos);

/// <summary>Resultado de una pasada del envío a la DGII.</summary>
public sealed record ProcesoFiscalDto(int Enviados, int Consultados, int Anulaciones);

// ---------- Pasarela DGII ----------

/// <param name="HuboComunicacion">false: no se llegó a la DGII (red, autenticación, certificado): se reintenta.</param>
/// <param name="Estado">Respuesta definitiva o "en proceso"; null si solo devolvió el TrackId.</param>
public sealed record RespuestaDgii(bool HuboComunicacion, EstadoFiscal? Estado, string? TrackId, string? Mensajes)
{
    public static RespuestaDgii SinComunicacion(string mensaje) => new(false, null, null, mensaje);
}

/// <summary>Lo que el servidor verificó del XML que firmó la caja.</summary>
public sealed record ValidacionComprobanteDto(bool Valido, string? Error, string? ENcf, string? RncEmisor, string? RncComprador, decimal MontoTotal)
{
    public static ValidacionComprobanteDto Invalido(string error) => new(false, error, null, null, null, 0);
}
