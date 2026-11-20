using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Caja.Infraestructura.Persistencia.Modelos;

/// <summary>
/// e-CF de una venta o de una devolución (nota de crédito E34) en la caja (flujo 3.10): firmado aquí, subido al servidor y con el último estado
/// de la DGII que informó el servidor. El XML firmado no se modifica nunca.
/// </summary>
public sealed class ComprobanteLocal
{
    /// <summary>Id del documento: la venta o, para una nota de crédito, la devolución.</summary>
    public Guid VentaId { get; set; }
    public string ENcf { get; set; } = string.Empty;
    public TipoComprobanteFiscal Tipo { get; set; }
    public EstadoFiscal Estado { get; set; }
    public bool EsResumen { get; set; }
    public string? Xml { get; set; }
    public string? XmlResumen { get; set; }
    public string? CodigoSeguridad { get; set; }
    public DateTimeOffset? FechaFirma { get; set; }

    /// <summary>Último error al firmar o al subir, o mensajes de la DGII.</summary>
    public string? Mensajes { get; set; }

    public int IntentosFirma { get; set; }

    // ---- Datos para el enlace del QR (sin volver a cargar el documento) ----
    public decimal MontoTotal { get; set; }
    public string? RncComprador { get; set; }
    public DateOnly? FechaEmision { get; set; }
    public DateTimeOffset ActualizadoEn { get; set; }
}
