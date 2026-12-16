using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.Logging;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Facturación electrónica (flujo 3.10, ADR 0011). Las cajas firman los e-CF y los suben; el servidor
/// verifica firma, XSD y que el e-NCF sea de esa caja, y los envía a la DGII: el e-CF completo (TrackId y
/// consulta posterior) o, para las facturas de consumo menores de RD$250,000, el resumen RFCE. Sin
/// comunicación se reintenta con espera progresiva; un rechazo es definitivo (el e-NCF no se reutiliza).
/// </summary>
public sealed class FacturacionService(
    IFacturacionRepository facturacion,
    ISecuenciaRepository secuencias,
    ITerminalRepository terminales,
    IEmpresaRepository empresas,
    IFiscalGateway dgii,
    IDocumentosFiscalesServidor documentos,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj,
    ILogger<FacturacionService> logger) : IFacturacionService
{
    public const int LoteEnvio = 50;
    public const int LoteConsulta = 100;

    /// <summary>Un comprobante sin respuesta de la DGII desde hace más de esto genera una alerta.</summary>
    public static readonly TimeSpan AvisoPendiente = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<ResultadoComprobanteDto>> RecibirAsync(
        Guid terminalId, IReadOnlyList<ComprobanteEntranteDto> comprobantes, CancellationToken cancellationToken)
    {
        if (await terminales.ObtenerPorIdAsync(terminalId, cancellationToken) is not { EstaActiva: true })
        {
            throw new DominioException("La caja no está registrada o fue dada de baja.");
        }

        var rncEmpresa = SoloDigitos((await empresas.ObtenerAsync(cancellationToken))?.Rnc);
        var resultados = new List<ResultadoComprobanteDto>(comprobantes.Count);
        foreach (var c in comprobantes)
        {
            var previo = await facturacion.ObtenerPorENcfAsync(c.ENcf, cancellationToken);
            if (previo is not null)
            {
                resultados.Add(previo.TerminalId == terminalId
                    ? new ResultadoComprobanteDto(c.ENcf, EstadosRecepcionComprobante.YaRecibido, null)
                    : new ResultadoComprobanteDto(c.ENcf, EstadosRecepcionComprobante.Rechazado, "El e-NCF ya fue recibido de otra caja."));
                continue;
            }

            var error = await ValidarAsync(terminalId, rncEmpresa, c, cancellationToken);
            if (error.Mensaje is not null)
            {
                logger.LogWarning("Comprobante {ENcf} de la caja {Terminal} rechazado al recibirlo: {Error}", c.ENcf, terminalId, error.Mensaje);
                resultados.Add(new ResultadoComprobanteDto(c.ENcf, EstadosRecepcionComprobante.Rechazado, error.Mensaje));
                continue;
            }

            facturacion.Agregar(new ComprobanteFiscal(terminalId, c.VentaId, c.ENcf, c.Tipo, c.EsResumen, c.Xml, c.XmlResumen,
                c.CodigoSeguridad, c.FechaFirma.ToUniversalTime(), error.Validacion!.MontoTotal, error.Validacion.RncComprador, reloj.GetUtcNow()));
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
            resultados.Add(new ResultadoComprobanteDto(c.ENcf, EstadosRecepcionComprobante.Recibido, null));
        }

        return resultados;
    }

    public async Task<EstadosCajaDto> ConsultarEstadosAsync(Guid terminalId, IReadOnlyList<string> encfs, CancellationToken cancellationToken)
    {
        var ambiente = (await facturacion.ObtenerConfiguracionAsync(cancellationToken))?.Ambiente ?? AmbienteDgii.Pruebas;
        var lista = encfs.Count == 0 ? [] : await facturacion.ListarDeCajaAsync(terminalId, encfs.Take(500).ToList(), cancellationToken);
        return new EstadosCajaDto(ambiente, lista.Select(c => new EstadoComprobanteDto(c.ENcf, c.Estado, c.Mensajes)).ToList());
    }

    public async Task<ProcesoFiscalDto> ProcesarPendientesAsync(CancellationToken cancellationToken)
    {
        var configuracion = await facturacion.ObtenerConfiguracionAsync(cancellationToken);
        if (configuracion is not { EnvioActivo: true, HuellaCertificado: { } huella })
        {
            return new ProcesoFiscalDto(0, 0, 0);
        }

        var rnc = SoloDigitos((await empresas.ObtenerAsync(cancellationToken))?.Rnc);
        var ambiente = configuracion.Ambiente;
        int enviados = 0, consultados = 0, anulaciones = 0;

        foreach (var c in await facturacion.ListarParaEnviarAsync(reloj.GetUtcNow(), LoteEnvio, cancellationToken))
        {
            var respuesta = c.EsResumen
                ? await dgii.EnviarResumenAsync(ambiente, huella, rnc, c.ENcf, c.XmlResumen!, cancellationToken)
                : await dgii.EnviarEcfAsync(ambiente, huella, rnc, c.ENcf, c.Xml, cancellationToken);
            Aplicar(c, respuesta);
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
            enviados++;
        }

        foreach (var c in await facturacion.ListarParaConsultarAsync(reloj.GetUtcNow(), LoteConsulta, cancellationToken))
        {
            var respuesta = await dgii.ConsultarAsync(ambiente, huella, c.TrackId!, cancellationToken);
            Aplicar(c, respuesta with { TrackId = null });
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
            consultados++;
        }

        foreach (var a in await facturacion.ListarAnulacionesParaEnviarAsync(reloj.GetUtcNow(), cancellationToken))
        {
            try
            {
                if (a.Xml is null)
                {
                    a.RegistrarXml(documentos.CrearAnecf(rnc, a.Tipo, a.Desde, a.Hasta, reloj.GetUtcNow(), huella));
                }

                var respuesta = await dgii.AnularAsync(ambiente, huella, rnc, a.Xml!, cancellationToken);
                if (respuesta.HuboComunicacion)
                {
                    a.RegistrarResultado(respuesta.Estado switch
                    {
                        EstadoFiscal.Aceptado => EstadoAnulacion.Aceptada,
                        EstadoFiscal.AceptadoCondicional => EstadoAnulacion.Parcial,
                        _ => EstadoAnulacion.Rechazada,
                    }, respuesta.Mensajes, reloj.GetUtcNow());
                }
                else
                {
                    a.RegistrarErrorComunicacion(respuesta.Mensajes ?? "Sin comunicación con la DGII.", reloj.GetUtcNow());
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                a.RegistrarErrorComunicacion(ex.Message, reloj.GetUtcNow());
            }

            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
            anulaciones++;
        }

        return new ProcesoFiscalDto(enviados, consultados, anulaciones);
    }

    public async Task<ResumenFacturacionDto> ResumirAsync(CancellationToken cancellationToken)
    {
        var porEstado = await facturacion.ContarPorEstadoAsync(cancellationToken);
        var masAntiguo = await facturacion.PendienteMasAntiguoAsync(cancellationToken);
        var configuracion = await ObtenerConfiguracionAsync(cancellationToken);
        var alertas = new List<AlertaSecuenciaDto>();

        if (porEstado.GetValueOrDefault(EstadoFiscal.Rechazado) is var rechazados and > 0)
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Error,
                $"{rechazados} comprobante(s) rechazado(s) por la DGII: revise el motivo y corríjalos con una nota de crédito."));
        }

        var pendientes = porEstado.Where(p => !EstadosFiscales.EsFinal(p.Key)).Sum(p => p.Value);
        if (pendientes > 0 && !configuracion.EnvioActivo)
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"El envío a la DGII está apagado y hay {pendientes} comprobante(s) esperando. Actívelo en Configuración fiscal."));
        }

        if (masAntiguo is { } fecha && reloj.GetUtcNow() - fecha > AvisoPendiente)
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Error,
                $"Hay comprobantes sin respuesta de la DGII desde el {fecha.ToOffset(TimeSpan.FromHours(-4)):dd/MM/yyyy HH:mm}: revise la conexión a internet y el certificado."));
        }

        if (configuracion.Ambiente != AmbienteDgii.Produccion)
        {
            alertas.Add(new AlertaSecuenciaDto(NivelAlerta.Advertencia,
                $"Ambiente {EstadosFiscales.NombreAmbiente(configuracion.Ambiente)}: los comprobantes no tienen validez fiscal."));
        }

        return new ResumenFacturacionDto(porEstado, masAntiguo, configuracion, alertas);
    }

    public async Task<IReadOnlyList<ComprobanteResumenDto>> ListarAsync(EstadoFiscal? estado, int maximo, CancellationToken cancellationToken)
    {
        var numeros = await NumerosCajaAsync(cancellationToken);
        var lista = await facturacion.ListarAsync(estado, Math.Clamp(maximo, 1, 1000), cancellationToken);
        return lista.Select(c => Mapear(c, numeros)).ToList();
    }

    public async Task<ComprobanteDetalleDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken)
    {
        var c = await facturacion.ObtenerAsync(id, cancellationToken);
        return c is null ? null : new ComprobanteDetalleDto(Mapear(c, await NumerosCajaAsync(cancellationToken)), c.CodigoSeguridad, c.Xml, c.XmlResumen);
    }

    public async Task ReintentarAsync(Guid id, CancellationToken cancellationToken)
    {
        var c = await facturacion.ObtenerAsync(id, cancellationToken) ?? throw new DominioException("El comprobante no existe.");
        c.ReintentarAhora(reloj.GetUtcNow());
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<ConfiguracionFiscalDto> ObtenerConfiguracionAsync(CancellationToken cancellationToken)
    {
        var c = await facturacion.ObtenerConfiguracionAsync(cancellationToken);
        if (c is null)
        {
            return new ConfiguracionFiscalDto(AmbienteDgii.Pruebas, null, false, null);
        }

        var certificado = c.HuellaCertificado is null
            ? null
            : documentos.ListarCertificados().FirstOrDefault(x => x.Huella == c.HuellaCertificado)?.Descripcion ?? "No se encuentra en el almacén de Windows";
        return new ConfiguracionFiscalDto(c.Ambiente, c.HuellaCertificado, c.EnvioActivo, certificado);
    }

    public async Task GuardarConfiguracionAsync(GuardarConfiguracionFiscalDto dto, CancellationToken cancellationToken)
    {
        var c = await facturacion.ObtenerConfiguracionAsync(cancellationToken);
        if (c is null)
        {
            c = new ConfiguracionFiscal(dto.Ambiente);
            facturacion.AgregarConfiguracion(c);
        }

        c.Actualizar(dto.Ambiente, dto.HuellaCertificado, dto.EnvioActivo);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public IReadOnlyList<CertificadoDto> ListarCertificados() => documentos.ListarCertificados();

    public async Task<IReadOnlyList<AnulacionDto>> ListarAnulacionesAsync(CancellationToken cancellationToken) =>
        (await facturacion.ListarAnulacionesAsync(cancellationToken))
            .OrderByDescending(a => a.SolicitadaEn)
            .Select(a => new AnulacionDto(a.Id, a.Tipo, a.Desde, a.Hasta, a.Cantidad, a.Motivo, a.Estado, a.SolicitadaEn, a.ResueltaEn, a.Mensajes, a.Intentos))
            .ToList();

    public async Task<Guid> AnularLibresDeAsignacionAsync(Guid asignacionId, CancellationToken cancellationToken)
    {
        var asignacion = await secuencias.ObtenerAsignacionAsync(asignacionId, cancellationToken) ?? throw new DominioException("La asignación no existe.");
        if (asignacion.AnularDesde is not { } desde || asignacion.AnularHasta is not { } hasta)
        {
            throw new DominioException("La secuencia no tiene números libres para anular: concíliela primero.");
        }

        var numero = (await terminales.ObtenerPorIdAsync(asignacion.TerminalId, cancellationToken))?.Numero;
        var anulacion = new AnulacionSecuencia(asignacion.Tipo, desde, hasta, $"Números libres de la Caja {numero} dada de baja", asignacion.Id, null, reloj.GetUtcNow());
        asignacion.RegistrarAnulacion(anulacion.Id);
        facturacion.AgregarAnulacion(anulacion);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return anulacion.Id;
    }

    public async Task<Guid> AnularNoAsignadosDeRangoAsync(Guid rangoId, CancellationToken cancellationToken)
    {
        var rango = await secuencias.ObtenerRangoAsync(rangoId, cancellationToken) ?? throw new DominioException("El rango no existe.");

        // Con la asignación a mano los tramos de las cajas pueden estar en cualquier parte del rango: se anulan solo los
        // huecos que no están en ningún bloque ni anulados antes (nunca un número que una caja tiene asignado).
        var ocupados = (await secuencias.ListarAsignacionesAsync(cancellationToken)).Where(a => a.Tipo == rango.Tipo).Select(a => (a.Desde, a.Hasta))
            .Concat((await facturacion.ListarAnulacionesAsync(cancellationToken)).Where(a => a.Tipo == rango.Tipo).Select(a => (a.Desde, a.Hasta)))
            // En un tipo del panel, lo que el panel ya emitió de este rango tampoco se anula.
            .Concat(rango.TomadoPorElPanel is { } tomado ? [tomado] : []);
        var libres = TramosLibres.Calcular(rango.Desde, rango.Hasta, ocupados);
        if (libres.Count == 0)
        {
            throw new DominioException("El rango no tiene números sin asignar.");
        }

        var motivo = $"Números no asignados del rango {TiposComprobante.Codigo(rango.Tipo)} {rango.Desde}–{rango.Hasta}";
        var ahora = reloj.GetUtcNow();
        var anulaciones = libres.Select(t => new AnulacionSecuencia(rango.Tipo, t.Desde, t.Hasta, motivo, null, rango.Id, ahora)).ToList();
        foreach (var anulacion in anulaciones)
        {
            facturacion.AgregarAnulacion(anulacion);
        }

        rango.CerrarPool();
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return anulaciones[0].Id;
    }

    private void Aplicar(ComprobanteFiscal c, RespuestaDgii respuesta)
    {
        var ahora = reloj.GetUtcNow();
        if (!respuesta.HuboComunicacion)
        {
            c.RegistrarErrorComunicacion(respuesta.Mensajes ?? "Sin comunicación con la DGII.", ahora);
            return;
        }

        if (respuesta.TrackId is { } trackId)
        {
            c.RegistrarRecepcion(trackId, ahora);
        }

        if (respuesta.Estado is { } estado)
        {
            c.RegistrarResultado(estado, respuesta.Mensajes, ahora);
        }
        else if (respuesta.TrackId is null)
        {
            // La DGII respondió sin TrackId ni estado: se trata como rechazo con su mensaje.
            c.RegistrarResultado(EstadoFiscal.Rechazado, respuesta.Mensajes ?? "La DGII no devolvió TrackId.", ahora);
        }
    }

    private async Task<(string? Mensaje, ValidacionComprobanteDto? Validacion)> ValidarAsync(
        Guid terminalId, string rncEmpresa, ComprobanteEntranteDto c, CancellationToken cancellationToken)
    {
        if (!NumeroENcf.TryLeer(c.ENcf, out var tipo, out var secuencia) || tipo != c.Tipo)
        {
            return ($"El e-NCF {c.ENcf} no es válido para el tipo {(int)c.Tipo}.", null);
        }

        if (await secuencias.ObtenerAsignacionQueContieneAsync(terminalId, tipo, secuencia, cancellationToken) is null)
        {
            return ($"El e-NCF {c.ENcf} no pertenece a ninguna secuencia asignada a esta caja.", null);
        }

        if (c.EsResumen != (tipo == TipoComprobanteFiscal.Consumo && c.XmlResumen is not null))
        {
            return ("El resumen (RFCE) no corresponde a este comprobante.", null);
        }

        var validacion = documentos.Validar(c.Xml, c.XmlResumen, tipo);
        if (!validacion.Valido)
        {
            return (validacion.Error, null);
        }

        if (validacion.ENcf != c.ENcf)
        {
            return ($"El XML tiene el e-NCF {validacion.ENcf}, pero se envió como {c.ENcf}.", null);
        }

        if (validacion.RncEmisor != rncEmpresa)
        {
            return ($"El RNC del emisor del XML ({validacion.RncEmisor}) no es el de la empresa ({rncEmpresa}).", null);
        }

        return (null, validacion);
    }

    private async Task<Dictionary<Guid, int>> NumerosCajaAsync(CancellationToken cancellationToken) =>
        (await terminales.ListarAsync(cancellationToken)).ToDictionary(t => t.Id, t => t.Numero);

    private static ComprobanteResumenDto Mapear(ComprobanteFiscal c, IReadOnlyDictionary<Guid, int> numeros) => new(
        c.Id, c.ENcf, c.Tipo, c.TerminalId is { } caja ? numeros.GetValueOrDefault(caja) : 0, c.FechaFirma, c.MontoTotal, c.RncComprador, c.EsResumen,
        c.Estado, c.TrackId, c.Intentos, c.ProximoIntento, c.Mensajes);

    private static string SoloDigitos(string? valor) => new((valor ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
}
