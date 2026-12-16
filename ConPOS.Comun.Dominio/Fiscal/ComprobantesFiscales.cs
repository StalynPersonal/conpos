using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Fiscal;

/// <summary>Reintentos ante errores de comunicación con la DGII: espera progresiva hasta 1 hora.</summary>
public static class EsperaFiscal
{
    public static readonly TimeSpan Maxima = TimeSpan.FromHours(1);

    public static TimeSpan Calcular(int intentos) =>
        intentos <= 0 ? TimeSpan.Zero : TimeSpan.FromMinutes(Math.Min(Math.Pow(2, intentos - 1), Maxima.TotalMinutes));
}

/// <summary>
/// e-CF firmado por una caja y recibido en el servidor, que lo envía a la DGII (flujo 3.10). El XML no
/// se modifica nunca: es el documento firmado. Si la DGII lo rechaza, el e-NCF no se reutiliza.
/// </summary>
public sealed class ComprobanteFiscal : BaseEntity, INoAuditable
{
    public const int LargoMensajes = 2000;

    private ComprobanteFiscal() { }

    /// <param name="terminalId">Caja que lo firmó, o null si lo emitió el servidor (E41, E43).</param>
    public ComprobanteFiscal(
        Guid? terminalId, Guid ventaId, string encf, TipoComprobanteFiscal tipo, bool esResumen, string xml, string? xmlResumen,
        string codigoSeguridad, DateTimeOffset fechaFirma, decimal montoTotal, string? rncComprador, DateTimeOffset ahora)
    {
        if (esResumen && string.IsNullOrWhiteSpace(xmlResumen))
        {
            throw new DominioException("Falta el resumen (RFCE) de la factura de consumo.");
        }

        TerminalId = terminalId is { } caja ? Guardia.Id(caja, "La caja") : null;
        VentaId = ventaId;
        ENcf = Guardia.Texto(encf, "El e-NCF", 13);
        Tipo = tipo;
        EsResumen = esResumen;
        Xml = Guardia.Texto(xml, "El XML", int.MaxValue);
        XmlResumen = xmlResumen;
        CodigoSeguridad = Guardia.Texto(codigoSeguridad, "El código de seguridad", 6);
        FechaFirma = fechaFirma;
        MontoTotal = montoTotal;
        RncComprador = rncComprador;
        RecibidoEn = ahora;
        ProximoIntento = ahora;
        Estado = EstadoFiscal.PendienteEnvio;
    }

    public Guid? TerminalId { get; private set; }

    /// <summary>Documento de origen: venta, devolución, recepción de compra o gasto.</summary>
    public Guid VentaId { get; private set; }

    public string ENcf { get; private set; } = string.Empty;
    public TipoComprobanteFiscal Tipo { get; private set; }

    /// <summary>Factura de consumo menor de RD$250,000: a la DGII va el resumen (RFCE).</summary>
    public bool EsResumen { get; private set; }

    public string Xml { get; private set; } = string.Empty;
    public string? XmlResumen { get; private set; }
    public string CodigoSeguridad { get; private set; } = string.Empty;
    public DateTimeOffset FechaFirma { get; private set; }
    public decimal MontoTotal { get; private set; }
    public string? RncComprador { get; private set; }
    public DateTimeOffset RecibidoEn { get; private set; }

    public EstadoFiscal Estado { get; private set; }
    public string? TrackId { get; private set; }
    public string? Mensajes { get; private set; }
    public int Intentos { get; private set; }
    public DateTimeOffset ProximoIntento { get; private set; }
    public DateTimeOffset? EnviadoEn { get; private set; }
    public DateTimeOffset? ResueltoEn { get; private set; }

    /// <summary>Cuándo se copió al archivo de e-CF en disco (conservación a largo plazo); null = aún no archivado.</summary>
    public DateTimeOffset? ExportadoEn { get; private set; }

    public bool EsFinal => EstadosFiscales.EsFinal(Estado);

    /// <summary>Queda marcado como ya guardado en el archivo de e-CF en disco, para no volver a escribirlo.</summary>
    public void MarcarExportado(DateTimeOffset ahora) => ExportadoEn = ahora;

    /// <summary>La DGII lo recibió y devolvió el TrackId: queda en proceso de validación.</summary>
    public void RegistrarRecepcion(string trackId, DateTimeOffset ahora)
    {
        TrackId = Guardia.Texto(trackId, "El TrackId", 100);
        Estado = EstadoFiscal.EnProceso;
        EnviadoEn = ahora;
        Intentos = 0;
        ProximoIntento = ahora.AddSeconds(30);
    }

    /// <summary>Resultado de la DGII (envío del resumen o consulta del TrackId).</summary>
    public void RegistrarResultado(EstadoFiscal estado, string? mensajes, DateTimeOffset ahora)
    {
        if (estado is not (EstadoFiscal.Aceptado or EstadoFiscal.AceptadoCondicional or EstadoFiscal.Rechazado or EstadoFiscal.EnProceso))
        {
            throw new DominioException("Resultado de la DGII no válido.");
        }

        Mensajes = Recortar(mensajes);
        EnviadoEn ??= ahora;
        if (estado == EstadoFiscal.EnProceso)
        {
            // Sigue en validación: se vuelve a consultar en un minuto.
            Estado = EstadoFiscal.EnProceso;
            ProximoIntento = ahora.AddMinutes(1);
            return;
        }

        Estado = estado;
        ResueltoEn = ahora;
    }

    /// <summary>No hubo comunicación con la DGII (o falló la autenticación): se reintenta más tarde.</summary>
    public void RegistrarErrorComunicacion(string mensaje, DateTimeOffset ahora)
    {
        if (EsFinal)
        {
            return;
        }

        Intentos++;
        Mensajes = Recortar(mensaje);
        ProximoIntento = ahora + EsperaFiscal.Calcular(Intentos);
        if (Estado != EstadoFiscal.EnProceso)
        {
            Estado = EstadoFiscal.ErrorComunicacion;
        }
    }

    /// <summary>El administrador pide reintentar ya (no aplica a los rechazados: el e-NCF no se reutiliza).</summary>
    public void ReintentarAhora(DateTimeOffset ahora)
    {
        if (EsFinal)
        {
            throw new DominioException("El comprobante ya tiene una respuesta definitiva de la DGII.");
        }

        ProximoIntento = ahora;
    }

    private static string? Recortar(string? texto) =>
        texto is { Length: > LargoMensajes } ? texto[..LargoMensajes] : texto;
}

/// <summary>Datos de la DGII del servidor (una sola fila).</summary>
public sealed class ConfiguracionFiscal : EntidadAuditable
{
    private ConfiguracionFiscal() { }

    public ConfiguracionFiscal(AmbienteDgii ambiente)
    {
        Ambiente = ambiente;
    }

    public AmbienteDgii Ambiente { get; private set; }

    /// <summary>Huella (thumbprint) del certificado del servidor en el almacén de Windows: firma la semilla y el ANECF.</summary>
    public string? HuellaCertificado { get; private set; }

    /// <summary>Mientras esté apagado, los comprobantes se reciben de las cajas pero no se envían a la DGII.</summary>
    public bool EnvioActivo { get; private set; }

    public void Actualizar(AmbienteDgii ambiente, string? huellaCertificado, bool envioActivo)
    {
        if (!Enum.IsDefined(ambiente))
        {
            throw new DominioException("Ambiente de la DGII no reconocido.");
        }

        var huella = string.IsNullOrWhiteSpace(huellaCertificado) ? null : huellaCertificado.Replace(" ", string.Empty).ToUpperInvariant();
        if (envioActivo && huella is null)
        {
            throw new DominioException("Seleccione el certificado del servidor antes de activar el envío a la DGII.");
        }

        Ambiente = ambiente;
        HuellaCertificado = huella;
        EnvioActivo = envioActivo;
    }
}

public enum EstadoAnulacion
{
    Pendiente = 1,
    Aceptada = 2,
    Rechazada = 3,
    ErrorComunicacion = 4,

    /// <summary>La DGII anuló solo una parte (o respondió algo que no se reconoce): hay que revisar los mensajes.</summary>
    Parcial = 5,
}

public static class EstadosAnulacion
{
    public static string Nombre(EstadoAnulacion estado) => estado switch
    {
        EstadoAnulacion.Pendiente => "Pendiente",
        EstadoAnulacion.Aceptada => "Aceptada",
        EstadoAnulacion.Rechazada => "Rechazada",
        EstadoAnulacion.ErrorComunicacion => "Sin comunicación (se reintenta)",
        EstadoAnulacion.Parcial => "Parcial: revisar mensajes",
        _ => estado.ToString(),
    };
}

/// <summary>Anulación ante la DGII (ANECF) de un tramo de e-NCF que nunca se usó.</summary>
public sealed class AnulacionSecuencia : EntidadAuditable
{
    private AnulacionSecuencia() { }

    public AnulacionSecuencia(TipoComprobanteFiscal tipo, long desde, long hasta, string motivo, Guid? asignacionId, Guid? rangoId, DateTimeOffset ahora)
    {
        if (desde < 1 || hasta < desde)
        {
            throw new DominioException("El tramo a anular no es válido.");
        }

        Tipo = tipo;
        Desde = desde;
        Hasta = hasta;
        Motivo = Guardia.Texto(motivo, "El motivo", 200);
        AsignacionId = asignacionId;
        RangoId = rangoId;
        SolicitadaEn = ahora;
        ProximoIntento = ahora;
        Estado = EstadoAnulacion.Pendiente;
    }

    public TipoComprobanteFiscal Tipo { get; private set; }
    public long Desde { get; private set; }
    public long Hasta { get; private set; }
    public string Motivo { get; private set; } = string.Empty;
    public Guid? AsignacionId { get; private set; }
    public Guid? RangoId { get; private set; }
    public DateTimeOffset SolicitadaEn { get; private set; }
    public EstadoAnulacion Estado { get; private set; }
    public string? Xml { get; private set; }
    public string? Mensajes { get; private set; }
    public int Intentos { get; private set; }
    public DateTimeOffset ProximoIntento { get; private set; }
    public DateTimeOffset? ResueltaEn { get; private set; }

    public long Cantidad => Hasta - Desde + 1;

    public void RegistrarXml(string xml) => Xml = xml;

    public void RegistrarResultado(EstadoAnulacion estado, string? mensajes, DateTimeOffset ahora)
    {
        if (estado is not (EstadoAnulacion.Aceptada or EstadoAnulacion.Rechazada or EstadoAnulacion.Parcial))
        {
            throw new DominioException("El resultado de la anulación debe ser aceptada, rechazada o parcial.");
        }

        Estado = estado;
        Mensajes = mensajes is { Length: > ComprobanteFiscal.LargoMensajes } m ? m[..ComprobanteFiscal.LargoMensajes] : mensajes;
        ResueltaEn = ahora;
    }

    public void RegistrarErrorComunicacion(string mensaje, DateTimeOffset ahora)
    {
        Intentos++;
        Estado = EstadoAnulacion.ErrorComunicacion;
        Mensajes = mensaje.Length > ComprobanteFiscal.LargoMensajes ? mensaje[..ComprobanteFiscal.LargoMensajes] : mensaje;
        ProximoIntento = ahora + EsperaFiscal.Calcular(Intentos);
    }
}
