using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Fiscal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ConPOS.Caja.Aplicacion.Servicios;

public sealed class CacheTokenServidor(TimeProvider reloj) : ICacheTokenServidor
{
    private static readonly TimeSpan Margen = TimeSpan.FromMinutes(5);
    private string? _token;
    private DateTimeOffset _expira;

    public string? Token => _token is not null && reloj.GetUtcNow() < _expira - Margen ? _token : null;

    public void Guardar(string token, DateTimeOffset expiraEn)
    {
        _token = token;
        _expira = expiraEn;
    }

    public void Invalidar() => _token = null;
}

/// <summary>
/// Una sincronización completa (flujo 3.13): verifica servidor y versión, sube el outbox (solo lo
/// confirmado deja de estar pendiente), baja los cambios por entidad con su cursor, pide e-NCF si
/// quedan pocos (flujo 3.12) y envía el latido.
/// </summary>
public sealed class SincronizacionService(
    IRegistroCajaService registro,
    IEstadoConexionService estadoConexion,
    IClienteServidor cliente,
    IAlmacenLocal almacenLocal,
    IAlmacenSincronizacion almacen,
    ISecuenciasLocales secuencias,
    IComprobantesFiscales comprobantes,
    ICacheTokenServidor cacheToken,
    IInformacionCaja informacion,
    ISesionCaja sesion,
    IVentaEnCurso ventaEnCurso,
    IRespaldoLocal respaldoLocal,
    IActualizacionesCaja actualizaciones,
    TimeProvider reloj) : ISincronizacionService
{
    public const int LoteSubida = 50;
    public const int LoteBajada = 500;
    public const int LoteComprobantes = 20;

    public async Task<ResultadoSincronizacionDto> SincronizarAsync(CancellationToken cancellationToken)
    {
        if (!await registro.EstaRegistradaAsync(cancellationToken))
        {
            return await ResultadoAsync(false, "La caja no está registrada.", 0, 0, 0, cancellationToken);
        }

        var estado = await estadoConexion.VerificarAsync(cancellationToken);
        if (!estado.ServidorDisponible)
        {
            return await ResultadoAsync(false, "Servidor no disponible: la caja sigue vendiendo y enviará todo al reconectarse.", 0, 0, 0, cancellationToken);
        }

        // Con el servidor a la vista: buscar versión nueva (como mucho una vez por hora). Si la caja quedó por debajo de la
        // mínima, es la única forma de volver a sincronizar.
        await actualizaciones.RevisarAsync(cancellationToken);

        if (estado.RequiereActualizacion)
        {
            return await ResultadoAsync(false, "Esta caja debe actualizarse: la sincronización queda detenida hasta entonces (se puede seguir vendiendo).", 0, 0, 0, cancellationToken);
        }

        int enviadas = 0, rechazadas = 0, recibidos = 0, secuenciasRecibidas = 0, comprobantesEnviados = 0;
        var avisos = new List<string>();
        try
        {
            (enviadas, rechazadas) = await SubirAsync(cancellationToken);
            foreach (var entidad in EntidadesSincronizadas.EnOrden)
            {
                recibidos += await BajarAsync(entidad, cancellationToken);
            }

            // Datos de la empresa y la sucursal, y parámetros que fija el servidor (cambian desde el panel).
            var configuracion = await LlamarAsync(token => cliente.ObtenerConfiguracionAsync(token, cancellationToken), cancellationToken);
            await almacenLocal.ActualizarConfiguracionAsync(configuracion, cancellationToken);

            await VerificarSesionAsync(cancellationToken);
            secuenciasRecibidas = await AsignarSecuenciasAsync(avisos, cancellationToken);
            comprobantesEnviados = await SincronizarComprobantesAsync(avisos, cancellationToken);

            var pendientes = await almacen.ContarPendientesAsync(cancellationToken);
            var consumo = await secuencias.ObtenerConsumoAsync(cancellationToken);
            await LlamarAsync(token => cliente.EnviarLatidoAsync(
                token, new LatidoRequest(informacion.VersionLocal, pendientes, reloj.GetUtcNow(), informacion.DiscoLibreMb, consumo), cancellationToken), cancellationToken);
            await SubirRespaldoAsync(avisos, cancellationToken);
        }
        catch (ErrorSincronizacion ex)
        {
            return await ResultadoAsync(false, ex.Message, enviadas, rechazadas, recibidos, cancellationToken, secuenciasRecibidas, avisos, comprobantesEnviados);
        }

        var mensaje = rechazadas > 0
            ? $"Sincronizada con {rechazadas} operación(es) rechazada(s) por el servidor: revise Estado."
            : avisos.Count > 0 ? "Sincronizada con avisos: revise Estado." : "Sincronizada.";
        return await ResultadoAsync(rechazadas == 0, mensaje, enviadas, rechazadas, recibidos, cancellationToken, secuenciasRecibidas, avisos, comprobantesEnviados);
    }

    /// <summary>Sube al servidor el respaldo local más nuevo que todavía no subió (flujo 3.23). Si falla, solo avisa.</summary>
    private async Task SubirRespaldoAsync(List<string> avisos, CancellationToken cancellationToken)
    {
        if (respaldoLocal.Listar().FirstOrDefault() is not { Subido: false } respaldo)
        {
            return;
        }

        try
        {
            await LlamarAsync(async token =>
            {
                await using var contenido = respaldoLocal.Abrir(respaldo.Ruta);
                return await cliente.EnviarRespaldoAsync(token, respaldo.Nombre, contenido, cancellationToken);
            }, cancellationToken);
            respaldoLocal.MarcarSubido(respaldo.Ruta);
        }
        catch (ErrorSincronizacion ex)
        {
            avisos.Add($"No se pudo subir el respaldo de la caja: {ex.Message}");
        }
    }

    /// <summary>
    /// Facturación electrónica (flujo 3.10): firma lo que quedó pendiente, sube los e-CF firmados y trae el
    /// estado ante la DGII de los que siguen sin respuesta definitiva.
    /// </summary>
    private async Task<int> SincronizarComprobantesAsync(List<string> avisos, CancellationToken cancellationToken)
    {
        await comprobantes.FirmarPendientesAsync(cancellationToken);

        var enviados = 0;
        while (true)
        {
            var lote = await comprobantes.ObtenerParaSubirAsync(LoteComprobantes, cancellationToken);
            if (lote.Count == 0)
            {
                break;
            }

            var respuesta = await LlamarAsync(token => cliente.EnviarComprobantesAsync(token, new EnviarComprobantesRequest(lote), cancellationToken), cancellationToken);
            await comprobantes.MarcarSubidosAsync(respuesta.Resultados, cancellationToken);
            enviados += respuesta.Resultados.Count(r => r.Estado != EstadosRecepcionSync.Rechazado);
            foreach (var r in respuesta.Resultados.Where(r => r.Estado == EstadosRecepcionSync.Rechazado))
            {
                avisos.Add($"El servidor no aceptó el comprobante {r.ENcf}: {r.Error}");
            }

            if (respuesta.Resultados.Count < lote.Count)
            {
                throw new ErrorSincronizacion("El servidor no confirmó todos los comprobantes enviados; se reintentará.");
            }
        }

        var pendientes = await comprobantes.ObtenerPendientesDeEstadoAsync(500, cancellationToken);
        var estados = await LlamarAsync(token => cliente.ConsultarEstadosFiscalesAsync(token, new EstadosFiscalesRequest(pendientes), cancellationToken), cancellationToken);
        await comprobantes.ActualizarEstadosAsync(estados, cancellationToken);
        return enviados;
    }

    /// <summary>
    /// Asignación de secuencia e-NCF (flujo 3.12). Primero baja las asignaciones activas: si una solicitud
    /// anterior se asignó pero la respuesta no llegó, aparece aquí y no se pide de nuevo. Después, por cada
    /// tipo habilitado con restantes en el umbral o por debajo, pide un bloque nuevo.
    /// </summary>
    private async Task<int> AsignarSecuenciasAsync(List<string> avisos, CancellationToken cancellationToken)
    {
        var estado = await LlamarAsync(token => cliente.ObtenerSecuenciasAsync(token, cancellationToken), cancellationToken);
        var recibidas = await secuencias.GuardarAsignacionesAsync(estado.Asignaciones, cancellationToken);
        await secuencias.ConfirmarAlDiaAsync(estado.UltimosNumeros, cancellationToken);

        foreach (var parametro in estado.Parametros.Where(p => p.Habilitado))
        {
            var tipo = (TipoComprobanteFiscal)parametro.Tipo;
            var restantes = await secuencias.ContarRestantesAsync(tipo, cancellationToken);
            if (restantes > parametro.Umbral)
            {
                continue;
            }

            var respuesta = await LlamarAsync(token => cliente.SolicitarSecuenciaAsync(
                token, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), parametro.Tipo, restantes), cancellationToken), cancellationToken);
            if (respuesta.Asignacion is { } asignacion)
            {
                recibidas += await secuencias.GuardarAsignacionesAsync([asignacion], cancellationToken);
            }
            else
            {
                avisos.Add(respuesta.Error ?? $"El servidor no asignó e-NCF {TiposComprobante.Codigo(tipo)}.");
            }
        }

        return recibidas;
    }

    private async Task<(int Enviadas, int Rechazadas)> SubirAsync(CancellationToken cancellationToken)
    {
        int enviadas = 0, rechazadas = 0;
        while (true)
        {
            var lote = await almacen.ObtenerPendientesAsync(LoteSubida, cancellationToken);
            if (lote.Count == 0)
            {
                await ConsultarRechazadasAsync(cancellationToken);
                return (enviadas, rechazadas);
            }

            var respuesta = await LlamarAsync(token => cliente.EnviarOperacionesAsync(token, new EnviarOperacionesRequest(lote), cancellationToken), cancellationToken);
            await almacen.MarcarResultadosAsync(respuesta.Resultados, cancellationToken);

            enviadas += respuesta.Resultados.Count(r => r.Estado != EstadosOperacionSync.Rechazada);
            rechazadas += respuesta.Resultados.Count(r => r.Estado == EstadosOperacionSync.Rechazada);

            // Si el servidor no respondió por todas, se corta para no repetir el mismo lote sin fin.
            if (respuesta.Resultados.Count < lote.Count)
            {
                throw new ErrorSincronizacion("El servidor no confirmó todas las operaciones enviadas; se reintentará.");
            }
        }
    }

    /// <summary>
    /// Vuelve a mandar las rechazadas (un lote por sincronización). El servidor responde "ya recibida" las que reprocesó
    /// desde el panel; las demás siguen rechazadas y no cuentan como un fallo nuevo.
    /// </summary>
    private async Task ConsultarRechazadasAsync(CancellationToken cancellationToken)
    {
        var rechazadas = await almacen.ObtenerRechazadasAsync(LoteSubida, cancellationToken);
        if (rechazadas.Count == 0)
        {
            return;
        }

        var respuesta = await LlamarAsync(token => cliente.EnviarOperacionesAsync(token, new EnviarOperacionesRequest(rechazadas), cancellationToken), cancellationToken);
        await almacen.MarcarResultadosAsync(respuesta.Resultados, cancellationToken);
    }

    private Task<int> BajarAsync(string entidad, CancellationToken cancellationToken) => entidad switch
    {
        EntidadesSincronizadas.Unidades => BajarAsync<UnidadSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Categorias => BajarAsync<CategoriaSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Marcas => BajarAsync<MarcaSync>(entidad, cancellationToken),
        EntidadesSincronizadas.MotivosDevolucion => BajarAsync<MotivoDevolucionSync>(entidad, cancellationToken),
        EntidadesSincronizadas.ComentariosDocumento => BajarAsync<ComentarioDocumentoSync>(entidad, cancellationToken),
        EntidadesSincronizadas.PoliticasDocumento => BajarAsync<PoliticaDocumentoSync>(entidad, cancellationToken),
        EntidadesSincronizadas.ListasPrecio => BajarAsync<ListaPrecioSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Productos => BajarAsync<ProductoSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Conversiones => BajarAsync<ConversionSync>(entidad, cancellationToken),
        EntidadesSincronizadas.CodigosBarras => BajarAsync<CodigoBarrasSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Precios => BajarAsync<PrecioSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Roles => BajarAsync<RolCajaResponse>(entidad, cancellationToken),
        EntidadesSincronizadas.Usuarios => BajarAsync<UsuarioCajaResponse>(entidad, cancellationToken),
        EntidadesSincronizadas.Existencias => BajarAsync<ExistenciaSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Clientes => BajarAsync<ClienteSync>(entidad, cancellationToken),
        EntidadesSincronizadas.CuentasCobrar => BajarAsync<CuentaCobrarSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Promociones => BajarAsync<PromocionSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Componentes => BajarAsync<ComponenteKitSync>(entidad, cancellationToken),
        EntidadesSincronizadas.Suplidores => BajarAsync<SuplidorSync>(entidad, cancellationToken),
        _ => throw new ErrorSincronizacion($"Entidad desconocida: {entidad}."),
    };

    /// <summary>Pide cambios desde el cursor hasta que el servidor dice que no hay más.</summary>
    private async Task<int> BajarAsync<T>(string entidad, CancellationToken cancellationToken)
    {
        var total = 0;
        while (true)
        {
            var desde = await almacen.ObtenerCursorAsync(entidad, cancellationToken);
            var cambios = await LlamarAsync(token => cliente.ObtenerCambiosAsync<T>(token, entidad, desde, LoteBajada, cancellationToken), cancellationToken);

            try
            {
                total += await almacen.AplicarAsync(entidad, cambios.Elementos, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Ej.: llegó un precio de un producto creado después de bajar los productos. El cursor no avanzó:
                // en la próxima sincronización llega el producto y se aplica todo.
                throw new ErrorSincronizacion($"No se pudieron aplicar los cambios de {entidad}; se reintentará. ({ex.GetBaseException().Message})");
            }

            if (!cambios.HayMas || cambios.Elementos.Count == 0)
            {
                return total;
            }
        }
    }

    /// <summary>Un usuario desactivado o eliminado en el servidor no puede seguir con la sesión abierta.</summary>
    private async Task VerificarSesionAsync(CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } actual)
        {
            return;
        }

        var usuario = await almacenLocal.ObtenerUsuarioAsync(actual.NombreUsuario, cancellationToken);
        if (usuario is { Activo: true })
        {
            return;
        }

        await almacenLocal.RegistrarAuditoriaAsync("CierreSesion", "Usuario", actual.UsuarioId, "Usuario desactivado en el servidor", actual.NombreUsuario, cancellationToken);
        ventaEnCurso.Limpiar();
        sesion.Cerrar();
    }

    /// <summary>Llama al servidor con el token vigente; si lo rechaza, pide uno nuevo y reintenta una vez.</summary>
    private async Task<T> LlamarAsync<T>(Func<string, Task<ResultadoServidor<T>>> llamada, CancellationToken cancellationToken) where T : class
    {
        for (var intento = 0; intento < 2; intento++)
        {
            var token = await TokenAsync(cancellationToken);
            var resultado = await llamada(token);
            if (resultado.Valor is { } valor)
            {
                return valor;
            }

            if (!resultado.NoAutorizado)
            {
                throw new ErrorSincronizacion(resultado.Error ?? "El servidor respondió con un error.");
            }

            cacheToken.Invalidar();
        }

        throw new ErrorSincronizacion("El servidor no acepta la credencial de esta caja. ¿Fue dada de baja?");
    }

    private async Task<string> TokenAsync(CancellationToken cancellationToken)
    {
        if (cacheToken.Token is { } vigente)
        {
            return vigente;
        }

        var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken)
            ?? throw new ErrorSincronizacion("La caja no está registrada.");
        var secreto = await almacenLocal.ObtenerSecretoAsync(cancellationToken)
            ?? throw new ErrorSincronizacion("La caja no tiene su credencial.");

        var respuesta = await cliente.ObtenerTokenAsync(new TokenTerminalRequest(configuracion.TerminalId, secreto, informacion.VersionLocal), cancellationToken);
        if (respuesta.Valor is not { } token)
        {
            throw new ErrorSincronizacion(respuesta.Error ?? "El servidor no entregó el token de la caja.");
        }

        cacheToken.Guardar(token.Token, token.ExpiraEn);
        return token.Token;
    }

    private async Task<ResultadoSincronizacionDto> ResultadoAsync(
        bool exitosa, string mensaje, int enviadas, int rechazadas, int recibidos, CancellationToken cancellationToken,
        int secuenciasRecibidas = 0, IReadOnlyList<string>? avisos = null, int comprobantesEnviados = 0) =>
        new(exitosa, mensaje, enviadas, rechazadas, recibidos, await almacen.ContarPendientesAsync(cancellationToken), reloj.GetUtcNow(),
            secuenciasRecibidas, avisos ?? [], comprobantesEnviados);

    private sealed class ErrorSincronizacion(string mensaje) : Exception(mensaje);
}

public sealed class MotorSincronizacion(
    IServiceScopeFactory alcances,
    TimeProvider reloj,
    ILogger<MotorSincronizacion> logger) : IMotorSincronizacion
{
    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _unaALaVez = new(1, 1);

    public ResultadoSincronizacionDto? Ultimo { get; private set; }

    public bool EnCurso => _unaALaVez.CurrentCount == 0;

    public event Action? Cambio;

    public async Task<ResultadoSincronizacionDto> SincronizarAhoraAsync(CancellationToken cancellationToken)
    {
        await _unaALaVez.WaitAsync(cancellationToken);
        try
        {
            Cambio?.Invoke();
            await using var alcance = alcances.CreateAsyncScope();
            try
            {
                // Respaldo local una vez al día (no depende del servidor); se sube en esta misma sincronización.
                await alcance.ServiceProvider.GetRequiredService<IRespaldosCaja>().RespaldarSiCorrespondeAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "No se pudo hacer el respaldo local");
            }

            ResultadoSincronizacionDto resultado;
            try
            {
                resultado = await alcance.ServiceProvider.GetRequiredService<ISincronizacionService>().SincronizarAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error inesperado al sincronizar");
                resultado = new ResultadoSincronizacionDto(false, $"Error al sincronizar: {ex.Message}", 0, 0, 0, Ultimo?.Pendientes ?? 0, reloj.GetUtcNow());
            }

            if (!resultado.Exitosa)
            {
                logger.LogInformation("Sincronización no completada: {Mensaje}", resultado.Mensaje);
            }

            Ultimo = resultado;
            return resultado;
        }
        finally
        {
            _unaALaVez.Release();
            Cambio?.Invoke();
        }
    }

    /// <summary>Cada <paramref name="intervalo"/>; si falla, espera el doble cada vez (hasta 5 minutos).</summary>
    public async Task EjecutarPeriodicamenteAsync(TimeSpan intervalo, CancellationToken cancellationToken)
    {
        var fallos = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var resultado = await SincronizarAhoraAsync(cancellationToken);
                fallos = resultado.Exitosa ? 0 : fallos + 1;
                await Task.Delay(Espera(intervalo, fallos), reloj, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public static TimeSpan Espera(TimeSpan intervalo, int fallos) =>
        fallos == 0
            ? intervalo
            : TimeSpan.FromSeconds(Math.Min(intervalo.TotalSeconds * Math.Pow(2, fallos - 1), Math.Max(intervalo.TotalSeconds, EsperaMaxima.TotalSeconds)));
}
