namespace ConPOS.Comun.Dominio.Fiscal;

/// <summary>Ambiente de la DGII al que se envían los e-CF.</summary>
public enum AmbienteDgii
{
    /// <summary>Pre-certificación (testecf): para probar sin efecto fiscal.</summary>
    Pruebas = 1,

    /// <summary>Certificación (certecf): el set de pruebas que exige la DGII para autorizar al emisor.</summary>
    Certificacion = 2,

    /// <summary>Producción (ecf): comprobantes con validez fiscal.</summary>
    Produccion = 3,
}

/// <summary>Estado de un e-CF ante la DGII (flujo 3.10).</summary>
public enum EstadoFiscal
{
    /// <summary>En la caja, todavía sin firmar (por ejemplo, sin certificado).</summary>
    PendienteFirma = 1,

    /// <summary>Firmado en la caja, aún no llega al servidor.</summary>
    Firmado = 2,

    /// <summary>En el servidor, esperando su envío a la DGII.</summary>
    PendienteEnvio = 3,

    /// <summary>La DGII lo recibió (tiene TrackId) y lo está validando.</summary>
    EnProceso = 4,

    Aceptado = 5,
    AceptadoCondicional = 6,

    /// <summary>Rechazado por la DGII: el e-NCF no se reutiliza; se corrige con nota de crédito.</summary>
    Rechazado = 7,

    /// <summary>No se pudo comunicar con la DGII: se reintenta con espera progresiva.</summary>
    ErrorComunicacion = 8,
}

public static class EstadosFiscales
{
    public static bool EsFinal(EstadoFiscal estado) =>
        estado is EstadoFiscal.Aceptado or EstadoFiscal.AceptadoCondicional or EstadoFiscal.Rechazado;

    public static string Nombre(EstadoFiscal estado) => estado switch
    {
        EstadoFiscal.PendienteFirma => "Pendiente de firma",
        EstadoFiscal.Firmado => "Firmado (en la caja)",
        EstadoFiscal.PendienteEnvio => "Pendiente de envío",
        EstadoFiscal.EnProceso => "En proceso (DGII)",
        EstadoFiscal.Aceptado => "Aceptado",
        EstadoFiscal.AceptadoCondicional => "Aceptado condicional",
        EstadoFiscal.Rechazado => "Rechazado",
        EstadoFiscal.ErrorComunicacion => "Error de comunicación",
        _ => estado.ToString(),
    };

    public static string NombreAmbiente(AmbienteDgii ambiente) => ambiente switch
    {
        AmbienteDgii.Pruebas => "Pruebas (testecf)",
        AmbienteDgii.Certificacion => "Certificación (certecf)",
        AmbienteDgii.Produccion => "Producción (ecf)",
        _ => ambiente.ToString(),
    };
}
