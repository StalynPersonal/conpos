using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>
/// Servicios web de la DGII (IFiscalGateway del plan). La autenticación (semilla firmada → token) es
/// interna. Nunca lanza por problemas de red: devuelve <see cref="RespuestaDgii.HuboComunicacion"/> = false.
/// </summary>
public interface IFiscalGateway
{
    Task<RespuestaDgii> EnviarEcfAsync(AmbienteDgii ambiente, string huellaCertificado, string rncEmisor, string encf, string xml, CancellationToken cancellationToken);

    /// <summary>Resumen de factura de consumo (RFCE): la DGII responde el resultado en el momento.</summary>
    Task<RespuestaDgii> EnviarResumenAsync(AmbienteDgii ambiente, string huellaCertificado, string rncEmisor, string encf, string xmlResumen, CancellationToken cancellationToken);

    Task<RespuestaDgii> ConsultarAsync(AmbienteDgii ambiente, string huellaCertificado, string trackId, CancellationToken cancellationToken);

    /// <summary>ANECF firmado. Estado Aceptado o Rechazado.</summary>
    Task<RespuestaDgii> AnularAsync(AmbienteDgii ambiente, string huellaCertificado, string rncEmisor, string xmlAnecf, CancellationToken cancellationToken);
}

/// <summary>Validación y firma de documentos fiscales en el servidor (lo implementa Infraestructura con ConPOS.Comun.Fiscal).</summary>
public interface IDocumentosFiscalesServidor
{
    /// <summary>Firma válida, XSD de la DGII y coherencia entre el e-CF y su resumen.</summary>
    ValidacionComprobanteDto Validar(string xml, string? xmlResumen, TipoComprobanteFiscal tipo);

    /// <summary>ANECF firmado con el certificado del servidor.</summary>
    string CrearAnecf(string rncEmisor, TipoComprobanteFiscal tipo, long desde, long hasta, DateTimeOffset fecha, string huellaCertificado);

    /// <summary>Comprobante de compras (E41) firmado con el certificado del servidor y validado contra el XSD.</summary>
    ComprobanteServidorDto EmitirCompra(Comun.Dominio.Compras.RecepcionCompra recepcion, Comun.Dominio.Compras.Suplidor suplidor, EmisorServidorDto emisor, DateOnly vencimientoSecuencia, string huellaCertificado);

    /// <summary>Nota de débito (E33) firmada con el certificado del servidor y validada contra el XSD.</summary>
    ComprobanteServidorDto EmitirNotaDebito(Comun.Dominio.Ventas.NotaDebito nota, EmisorServidorDto emisor, string huellaCertificado);

    /// <summary>Comprobante de gastos menores (E43) firmado con el certificado del servidor y validado contra el XSD.</summary>
    ComprobanteServidorDto EmitirGastoMenor(Comun.Dominio.Compras.Gasto gasto, EmisorServidorDto emisor, DateOnly vencimientoSecuencia, string huellaCertificado);

    /// <summary>Certificados con clave privada del almacén de Windows (equipo y usuario).</summary>
    IReadOnlyList<CertificadoDto> ListarCertificados();
}

/// <summary>Facturación electrónica (flujo 3.10): recepción de las cajas, envío a la DGII, estados y anulaciones.</summary>
public interface IFacturacionService
{
    // ---- Cajas ----
    Task<IReadOnlyList<ResultadoComprobanteDto>> RecibirAsync(Guid terminalId, IReadOnlyList<ComprobanteEntranteDto> comprobantes, CancellationToken cancellationToken);

    Task<EstadosCajaDto> ConsultarEstadosAsync(Guid terminalId, IReadOnlyList<string> encfs, CancellationToken cancellationToken);

    // ---- Envío (servicio en segundo plano) ----
    Task<ProcesoFiscalDto> ProcesarPendientesAsync(CancellationToken cancellationToken);

    // ---- Panel ----
    Task<ResumenFacturacionDto> ResumirAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ComprobanteResumenDto>> ListarAsync(EstadoFiscal? estado, int maximo, CancellationToken cancellationToken);

    Task<ComprobanteDetalleDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    Task ReintentarAsync(Guid id, CancellationToken cancellationToken);

    Task<ConfiguracionFiscalDto> ObtenerConfiguracionAsync(CancellationToken cancellationToken);

    Task GuardarConfiguracionAsync(GuardarConfiguracionFiscalDto dto, CancellationToken cancellationToken);

    IReadOnlyList<CertificadoDto> ListarCertificados();

    Task<IReadOnlyList<AnulacionDto>> ListarAnulacionesAsync(CancellationToken cancellationToken);

    /// <summary>Anula ante la DGII los números libres de una secuencia conciliada (caja dada de baja).</summary>
    Task<Guid> AnularLibresDeAsignacionAsync(Guid asignacionId, CancellationToken cancellationToken);

    /// <summary>Saca del pool lo no asignado de un rango y lo anula ante la DGII (por ejemplo, un rango vencido).</summary>
    Task<Guid> AnularNoAsignadosDeRangoAsync(Guid rangoId, CancellationToken cancellationToken);
}
