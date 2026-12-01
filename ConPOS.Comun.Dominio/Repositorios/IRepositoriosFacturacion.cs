using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Dominio.Repositorios;

/// <summary>Comprobantes recibidos de las cajas, su envío a la DGII y las anulaciones (flujo 3.10).</summary>
public interface IFacturacionRepository
{
    Task<ComprobanteFiscal?> ObtenerPorENcfAsync(string encf, CancellationToken cancellationToken);

    Task<ComprobanteFiscal?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    void Agregar(ComprobanteFiscal comprobante);

    Task<IReadOnlyList<ComprobanteFiscal>> ListarDeCajaAsync(Guid terminalId, IReadOnlyCollection<string> encfs, CancellationToken cancellationToken);

    /// <summary>Pendientes de envío o con error de comunicación cuyo próximo intento ya llegó.</summary>
    Task<IReadOnlyList<ComprobanteFiscal>> ListarParaEnviarAsync(DateTimeOffset ahora, int maximo, CancellationToken cancellationToken);

    /// <summary>En proceso en la DGII cuya próxima consulta ya llegó.</summary>
    Task<IReadOnlyList<ComprobanteFiscal>> ListarParaConsultarAsync(DateTimeOffset ahora, int maximo, CancellationToken cancellationToken);

    Task<IReadOnlyList<ComprobanteFiscal>> ListarAsync(EstadoFiscal? estado, int maximo, CancellationToken cancellationToken);

    /// <summary>Aceptados que aún no se copiaron al archivo de e-CF en disco (con seguimiento, para marcarlos).</summary>
    Task<IReadOnlyList<ComprobanteFiscal>> ListarParaArchivarAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>Aceptados firmados dentro del rango (por fecha de firma), para exportarlos a un .zip (solo lectura).</summary>
    Task<IReadOnlyList<ComprobanteFiscal>> ListarAceptadosPorFechaAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<EstadoFiscal, int>> ContarPorEstadoAsync(CancellationToken cancellationToken);

    /// <summary>Fecha de recepción del comprobante más antiguo que aún no tiene respuesta definitiva.</summary>
    Task<DateTimeOffset?> PendienteMasAntiguoAsync(CancellationToken cancellationToken);

    Task<ConfiguracionFiscal?> ObtenerConfiguracionAsync(CancellationToken cancellationToken);

    void AgregarConfiguracion(ConfiguracionFiscal configuracion);

    void AgregarAnulacion(AnulacionSecuencia anulacion);

    Task<IReadOnlyList<AnulacionSecuencia>> ListarAnulacionesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AnulacionSecuencia>> ListarAnulacionesParaEnviarAsync(DateTimeOffset ahora, CancellationToken cancellationToken);
}
