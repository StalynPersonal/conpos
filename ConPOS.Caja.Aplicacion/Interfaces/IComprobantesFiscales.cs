using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Resultado de firmar el e-CF de una venta.</summary>
public sealed record ResultadoEmisionDto(bool Firmado, string? Error);

/// <summary>Datos fiscales que lleva la representación impresa.</summary>
public sealed record DatosFiscalesImpresionDto(EstadoFiscal Estado, string? CodigoSeguridad, DateTimeOffset? FechaFirma, string? UrlQr);

public sealed record ComprobanteConProblemaDto(Guid VentaId, string ENcf, EstadoFiscal Estado, string? Mensajes, DateTimeOffset ActualizadoEn);

/// <summary>Cuántos comprobantes hay en cada estado y cuáles necesitan atención.</summary>
public sealed record ResumenFiscalCajaDto(IReadOnlyDictionary<EstadoFiscal, int> PorEstado, IReadOnlyList<ComprobanteConProblemaDto> ConProblemas, bool TieneCertificado);

/// <summary>Certificado de firma disponible en el almacén de Windows.</summary>
public sealed record CertificadoCajaDto(string Huella, string Sujeto, string Emisor, DateTimeOffset VenceEn, string Almacen);

/// <summary>
/// e-CF de la caja (flujo 3.10): se arma, firma y valida al cobrar, sin conexión. Si no se puede firmar
/// (por ejemplo, sin certificado), la venta queda guardada y el comprobante "pendiente de firma".
/// </summary>
public interface IComprobantesFiscales
{
    /// <summary>Firma el e-CF de la venta. Nunca lanza: el error queda registrado y se reintenta.</summary>
    Task<ResultadoEmisionDto> EmitirAsync(Guid ventaId, CancellationToken cancellationToken);

    /// <summary>Reintenta los que quedaron pendientes de firma. Devuelve cuántos firmó.</summary>
    Task<int> FirmarPendientesAsync(CancellationToken cancellationToken);

    Task<DatosFiscalesImpresionDto?> ObtenerParaImpresionAsync(Guid ventaId, CancellationToken cancellationToken);

    /// <summary>URL del QR de consulta en la DGII de un comprobante de otra caja (misma empresa y ambiente).</summary>
    Task<string> UrlTimbreAsync(
        bool esResumen, string? rncComprador, string encf, DateOnly fechaEmision, decimal montoTotal, DateTimeOffset fechaFirma, string codigoSeguridad,
        CancellationToken cancellationToken);

    /// <summary>Firmados que el servidor aún no recibió.</summary>
    Task<IReadOnlyList<ComprobanteSync>> ObtenerParaSubirAsync(int maximo, CancellationToken cancellationToken);

    Task MarcarSubidosAsync(IReadOnlyList<ResultadoComprobanteSync> resultados, CancellationToken cancellationToken);

    /// <summary>e-NCF en el servidor que todavía no tienen respuesta definitiva de la DGII.</summary>
    Task<IReadOnlyList<string>> ObtenerPendientesDeEstadoAsync(int maximo, CancellationToken cancellationToken);

    Task ActualizarEstadosAsync(EstadosFiscalesResponse estados, CancellationToken cancellationToken);

    Task<ResumenFiscalCajaDto> ResumirAsync(CancellationToken cancellationToken);
}

public interface ICertificadosCaja
{
    IReadOnlyList<CertificadoCajaDto> Listar();
}
