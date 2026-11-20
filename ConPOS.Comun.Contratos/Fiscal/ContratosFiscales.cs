namespace ConPOS.Comun.Contratos.Fiscal;

/// <summary>e-CF firmado en la caja. Para las facturas de consumo menores de RD$250,000 viene también el RFCE.</summary>
public sealed record ComprobanteSync(
    Guid VentaId,
    string ENcf,
    int Tipo,
    bool EsResumen,
    string Xml,
    string? XmlResumen,
    string CodigoSeguridad,
    DateTimeOffset FechaFirma);

public sealed record EnviarComprobantesRequest(IReadOnlyList<ComprobanteSync> Comprobantes);

public static class EstadosRecepcionSync
{
    public const string Recibido = "Recibido";
    public const string YaRecibido = "YaRecibido";

    /// <summary>El servidor no lo acepta (firma, XSD o e-NCF ajeno): no se reintenta.</summary>
    public const string Rechazado = "Rechazado";
}

public sealed record ResultadoComprobanteSync(string ENcf, string Estado, string? Error);

public sealed record EnviarComprobantesResponse(IReadOnlyList<ResultadoComprobanteSync> Resultados);

public sealed record EstadosFiscalesRequest(IReadOnlyList<string> ENcfs);

/// <param name="Estado">Valor de EstadoFiscal.</param>
public sealed record EstadoFiscalSync(string ENcf, int Estado, string? Mensajes);

/// <param name="Ambiente">Ambiente de la DGII del servidor (para el enlace del código QR).</param>
public sealed record EstadosFiscalesResponse(int Ambiente, IReadOnlyList<EstadoFiscalSync> Estados);
