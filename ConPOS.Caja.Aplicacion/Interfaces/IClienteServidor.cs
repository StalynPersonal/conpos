using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Comun.Contratos.Terminales;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Comunicación de la caja con el servidor central. La caja siempre inicia la conexión.</summary>
public interface IClienteServidor
{
    /// <summary>Devuelve el estado del servidor, o <c>null</c> si no está disponible.</summary>
    Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken);

    /// <summary>Registra la caja en el servidor indicado (antes de tener uno configurado).</summary>
    Task<ResultadoServidor<RegistrarTerminalResponse>> RegistrarAsync(
        Uri servidor, RegistrarTerminalRequest solicitud, CancellationToken cancellationToken);

    Task<ResultadoServidor<TokenTerminalResponse>> ObtenerTokenAsync(TokenTerminalRequest solicitud, CancellationToken cancellationToken);

    // ---- Sincronización (con el token de la caja) ----

    Task<ResultadoServidor<EnviarOperacionesResponse>> EnviarOperacionesAsync(
        string token, EnviarOperacionesRequest solicitud, CancellationToken cancellationToken);

    Task<ResultadoServidor<CambiosResponse<T>>> ObtenerCambiosAsync<T>(
        string token, string entidad, long desde, int limite, CancellationToken cancellationToken);

    Task<ResultadoServidor<string>> EnviarLatidoAsync(string token, LatidoRequest latido, CancellationToken cancellationToken);

    /// <summary>Empresa, sucursal, almacén y parámetros vigentes de esta caja.</summary>
    Task<ResultadoServidor<ConfiguracionTerminalResponse>> ObtenerConfiguracionAsync(string token, CancellationToken cancellationToken);

    // ---- Asignación de secuencia e-NCF ----

    Task<ResultadoServidor<SecuenciasCajaResponse>> ObtenerSecuenciasAsync(string token, CancellationToken cancellationToken);

    Task<ResultadoServidor<SolicitarSecuenciaResponse>> SolicitarSecuenciaAsync(
        string token, SolicitarSecuenciaRequest solicitud, CancellationToken cancellationToken);

    // ---- Facturación electrónica ----

    Task<ResultadoServidor<EnviarComprobantesResponse>> EnviarComprobantesAsync(
        string token, EnviarComprobantesRequest solicitud, CancellationToken cancellationToken);

    Task<ResultadoServidor<EstadosFiscalesResponse>> ConsultarEstadosFiscalesAsync(
        string token, EstadosFiscalesRequest solicitud, CancellationToken cancellationToken);

    // ---- Consultas en línea ----

    /// <summary>NoEncontrado si no existe.</summary>
    Task<ResultadoServidor<CotizacionConsultaResponse>> ObtenerCotizacionAsync(string token, string numero, CancellationToken cancellationToken);

    /// <summary>NoEncontrado si no existe.</summary>
    Task<ResultadoServidor<VentaDevolucionResponse>> ObtenerVentaParaDevolucionAsync(string token, string encf, CancellationToken cancellationToken);

    /// <summary>Nota de crédito de cualquier caja y lo que otras cajas ya pagaron con ella (requiere conexión).</summary>
    Task<ResultadoServidor<NotaCreditoConsultaResponse>> ObtenerNotaCreditoAsync(string token, string encf, CancellationToken cancellationToken);

    /// <summary>Devolución de cualquier caja por número o e-NCF, para reimprimir su nota de crédito (requiere conexión).</summary>
    Task<ResultadoServidor<DevolucionConsultaResponse>> ObtenerDevolucionAsync(string token, string texto, CancellationToken cancellationToken);

    /// <summary>Recibo de ingreso de cualquier caja por su número, para reimprimirlo (requiere conexión).</summary>
    Task<ResultadoServidor<AbonoConsultaResponse>> ObtenerAbonoAsync(string token, string numero, CancellationToken cancellationToken);

    /// <summary>El servidor envía el PDF por correo con su configuración SMTP.</summary>
    Task<ResultadoServidor<string>> EnviarCorreoAsync(string token, EnviarCorreoRequest solicitud, CancellationToken cancellationToken);

    /// <summary>Sube la copia de la base local (flujo 3.23); el servidor guarda las últimas de cada caja.</summary>
    Task<ResultadoServidor<string>> EnviarRespaldoAsync(string token, string nombre, Stream contenido, CancellationToken cancellationToken);
}

/// <summary>Dirección del servidor: la guardada al registrar la caja, o la de appsettings.json.</summary>
public interface IUbicacionServidor
{
    Uri? Url { get; }
    void Establecer(Uri url);
}
