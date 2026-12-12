using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Fiscal;

/// <summary>Tipos de comprobante para los que se registran rangos y se asignan secuencias.</summary>
public static class TiposConSecuencia
{
    /// <summary>E46 y E47 no aplican a una ferretería (plan, sección 2).</summary>
    public static IReadOnlyList<TipoComprobanteFiscal> Admitidos { get; } =
    [
        TipoComprobanteFiscal.CreditoFiscal, TipoComprobanteFiscal.Consumo, TipoComprobanteFiscal.NotaDebito,
        TipoComprobanteFiscal.NotaCredito, TipoComprobanteFiscal.Compras, TipoComprobanteFiscal.GastosMenores,
        TipoComprobanteFiscal.RegimenesEspeciales, TipoComprobanteFiscal.Gubernamental,
    ];

    public static bool EsAdmitido(TipoComprobanteFiscal tipo) => Admitidos.Contains(tipo);

    public static void Validar(TipoComprobanteFiscal tipo)
    {
        if (!EsAdmitido(tipo))
        {
            throw new DominioException($"El tipo de comprobante {(int)tipo} no se usa en ConPOS.");
        }
    }
}

/// <summary>
/// Rango de secuencias autorizado por la DGII para un tipo de comprobante (pool del servidor). Los
/// números se reparten a las cajas en bloques contiguos y exclusivos, desde <see cref="SiguienteLibre"/>.
/// Un número asignado nunca vuelve al pool.
/// </summary>
public sealed class RangoSecuencia : EntidadAuditable
{
    private RangoSecuencia() { }

    public RangoSecuencia(TipoComprobanteFiscal tipo, long desde, long hasta, DateOnly vencimiento, DateOnly hoy)
    {
        TiposConSecuencia.Validar(tipo);
        if (desde < 1 || hasta > NumeroENcf.SecuenciaMaxima)
        {
            throw new DominioException("Las secuencias deben estar entre 1 y 9999999999.");
        }

        if (hasta < desde)
        {
            throw new DominioException("El final del rango no puede ser menor que el inicio.");
        }

        if (vencimiento < hoy)
        {
            throw new DominioException("La fecha de vencimiento ya pasó.");
        }

        Tipo = tipo;
        Desde = desde;
        Hasta = hasta;
        Vencimiento = vencimiento;
        SiguienteLibre = desde;
    }

    public TipoComprobanteFiscal Tipo { get; private set; }
    public long Desde { get; private set; }
    public long Hasta { get; private set; }
    public DateOnly Vencimiento { get; private set; }

    /// <summary>Primer número aún no asignado a ninguna caja (Hasta + 1 si está agotado).</summary>
    public long SiguienteLibre { get; private set; }

    public long Cantidad => Hasta - Desde + 1;
    public long Asignadas => SiguienteLibre - Desde;
    public long Disponibles => Hasta - SiguienteLibre + 1;

    public bool EstaVencido(DateOnly hoy) => hoy > Vencimiento;

    public bool SeSolapaCon(long desde, long hasta) => desde <= Hasta && hasta >= Desde;

    /// <summary>Reserva el siguiente bloque contiguo (o lo que quede del rango) y lo saca del pool.</summary>
    public (long Desde, long Hasta) Tomar(long cantidad, DateOnly hoy)
    {
        if (cantidad < 1)
        {
            throw new DominioException("La cantidad a asignar debe ser mayor que cero.");
        }

        if (EstaVencido(hoy))
        {
            throw new DominioException($"El rango {Desde}–{Hasta} venció el {Vencimiento:dd/MM/yyyy}.");
        }

        if (Disponibles == 0)
        {
            throw new DominioException($"El rango {Desde}–{Hasta} está agotado.");
        }

        var desde = SiguienteLibre;
        var hasta = desde + Math.Min(cantidad, Disponibles) - 1;
        SiguienteLibre = hasta + 1;
        return (desde, hasta);
    }

    /// <summary>Saca del pool lo que no se asignó (para anularlo ante la DGII): ya no se reparte.</summary>
    public (long Desde, long Hasta) RetirarDisponibles()
    {
        if (Disponibles == 0)
        {
            throw new DominioException("El rango no tiene números sin asignar.");
        }

        var tramo = (SiguienteLibre, Hasta);
        SiguienteLibre = Hasta + 1;
        return tramo;
    }
}

public enum EstadoAsignacion
{
    /// <summary>La caja la está usando.</summary>
    Activa = 1,

    /// <summary>La caja informó que usó el último número.</summary>
    Agotada = 2,

    /// <summary>La caja se dio de baja: nadie más usa estos números hasta conciliarlos.</summary>
    Congelada = 3,

    /// <summary>Conciliada: se sabe qué se usó, qué es incierto y qué se debe anular ante la DGII.</summary>
    Conciliada = 4,
}

/// <summary>
/// Bloque de secuencias asignado en exclusiva a una caja (flujo 3.12). La caja consume los números sin
/// conexión; el servidor lleva lo confirmado (ventas recibidas) y lo que la caja informa en el latido.
/// </summary>
public sealed class AsignacionSecuencia : EntidadAuditable
{
    private AsignacionSecuencia() { }

    public AsignacionSecuencia(Guid solicitudId, RangoSecuencia rango, Guid terminalId, long desde, long hasta, DateTimeOffset ahora)
    {
        if (desde < rango.Desde || hasta > rango.Hasta || hasta < desde)
        {
            throw new DominioException("El bloque asignado no pertenece al rango.");
        }

        SolicitudId = Guardia.Id(solicitudId, "La solicitud");
        RangoId = rango.Id;
        TerminalId = Guardia.Id(terminalId, "La caja");
        Tipo = rango.Tipo;
        Desde = desde;
        Hasta = hasta;
        Vencimiento = rango.Vencimiento;
        AsignadaEn = ahora;
        Estado = EstadoAsignacion.Activa;
    }

    /// <summary>Id que generó la caja al pedirla: si la pide otra vez (reintento) recibe la misma.</summary>
    public Guid SolicitudId { get; private set; }

    public Guid RangoId { get; private set; }
    public Guid TerminalId { get; private set; }
    public TipoComprobanteFiscal Tipo { get; private set; }
    public long Desde { get; private set; }
    public long Hasta { get; private set; }
    public DateOnly Vencimiento { get; private set; }
    public DateTimeOffset AsignadaEn { get; private set; }
    public EstadoAsignacion Estado { get; private set; }

    /// <summary>Números confirmados: ventas recibidas con un e-NCF de este bloque.</summary>
    public long Usadas { get; private set; }

    /// <summary>Mayor número confirmado.</summary>
    public long? UltimaUsada { get; private set; }

    /// <summary>Último número que la caja dice haber usado (latido); puede ir delante de lo confirmado.</summary>
    public long? UltimaReportada { get; private set; }

    // ---- Resultado de la conciliación ----
    public long? Inciertas { get; private set; }
    public long? AnularDesde { get; private set; }
    public long? AnularHasta { get; private set; }
    public DateTimeOffset? ConciliadaEn { get; private set; }
    public string? ConciliadaPor { get; private set; }

    /// <summary>Anulación (ANECF) solicitada para los números libres.</summary>
    public Guid? AnulacionId { get; private set; }

    public long Cantidad => Hasta - Desde + 1;

    /// <summary>Lo que queda según lo último que se sabe (confirmado o informado por la caja).</summary>
    public long RestantesConocidas => Hasta - UltimoConocido;

    public long LibresParaAnular => AnularDesde is { } d && AnularHasta is { } h ? h - d + 1 : 0;

    public bool Contiene(long secuencia) => secuencia >= Desde && secuencia <= Hasta;

    private long UltimoConocido => Math.Max(UltimaUsada ?? Desde - 1, UltimaReportada ?? Desde - 1);

    /// <summary>Llegó una venta con este número. El servidor ya verificó que no se repita.</summary>
    public void RegistrarUso(long secuencia)
    {
        if (!Contiene(secuencia))
        {
            throw new DominioException("El e-NCF no pertenece a este bloque.");
        }

        if (Estado == EstadoAsignacion.Conciliada)
        {
            throw new DominioException("La secuencia ya fue conciliada: no admite más comprobantes.");
        }

        Usadas++;
        UltimaUsada = Math.Max(UltimaUsada ?? 0, secuencia);
        RevisarAgotada();
    }

    /// <summary>Latido de la caja: hasta qué número consumió.</summary>
    public void ReportarConsumo(long ultimaUsada)
    {
        if (ultimaUsada < Desde || Estado == EstadoAsignacion.Conciliada)
        {
            return;
        }

        UltimaReportada = Math.Max(UltimaReportada ?? 0, Math.Min(ultimaUsada, Hasta));
        RevisarAgotada();
    }

    /// <summary>La caja se dio de baja: el bloque queda congelado hasta conciliarlo.</summary>
    public void Congelar()
    {
        if (Estado is EstadoAsignacion.Activa or EstadoAsignacion.Agotada)
        {
            Estado = EstadoAsignacion.Congelada;
        }
    }

    /// <summary>Se reactivó la caja (baja por error): el bloque congelado vuelve a estar disponible para ella. Lo ya conciliado no se toca.</summary>
    public void Descongelar()
    {
        if (Estado == EstadoAsignacion.Congelada)
        {
            Estado = EstadoAsignacion.Activa;
            RevisarAgotada();
        }
    }

    /// <summary>
    /// Separa el bloque en: usadas confirmadas, inciertas (la caja dijo haberlas usado pero no llegaron:
    /// nunca se reutilizan) y libres (nunca se usaron: se anulan ante la DGII con ANECF).
    /// </summary>
    public void Conciliar(string usuario, DateTimeOffset ahora)
    {
        if (Estado != EstadoAsignacion.Congelada)
        {
            throw new DominioException("Solo se concilia la secuencia de una caja dada de baja.");
        }

        var limite = UltimoConocido;
        Inciertas = limite - Desde + 1 - Usadas;
        if (limite < Hasta)
        {
            AnularDesde = limite + 1;
            AnularHasta = Hasta;
        }

        ConciliadaEn = ahora;
        ConciliadaPor = Guardia.Texto(usuario, "El usuario", 100);
        Estado = EstadoAsignacion.Conciliada;
    }

    public void RegistrarAnulacion(Guid anulacionId)
    {
        if (Estado != EstadoAsignacion.Conciliada || LibresParaAnular == 0)
        {
            throw new DominioException("Solo se anulan los números libres de una secuencia conciliada.");
        }

        if (AnulacionId is not null)
        {
            throw new DominioException("La anulación de esta secuencia ya se solicitó.");
        }

        AnulacionId = anulacionId;
    }

    private void RevisarAgotada()
    {
        if (Estado == EstadoAsignacion.Activa && UltimoConocido >= Hasta)
        {
            Estado = EstadoAsignacion.Agotada;
        }
    }
}

/// <summary>
/// Cuántos números se asignan por vez y con cuántos restantes la caja pide más, por tipo. Sin caja es
/// el valor general; con caja reemplaza al general solo para esa caja.
/// </summary>
public sealed class ParametroSecuencia : EntidadAuditable
{
    public const int CantidadMaxima = 100_000;

    private ParametroSecuencia() { }

    public ParametroSecuencia(TipoComprobanteFiscal tipo, Guid? terminalId, bool habilitado, int cantidad, int umbral)
    {
        TiposConSecuencia.Validar(tipo);
        if (terminalId == Guid.Empty)
        {
            throw new DominioException("La caja no es válida.");
        }

        Tipo = tipo;
        TerminalId = terminalId;
        Actualizar(habilitado, cantidad, umbral);
    }

    public TipoComprobanteFiscal Tipo { get; private set; }
    public Guid? TerminalId { get; private set; }
    public bool Habilitado { get; private set; }

    /// <summary>Tamaño de cada asignación.</summary>
    public int Cantidad { get; private set; }

    /// <summary>Con esta cantidad restante (o menos) la caja pide otra asignación.</summary>
    public int Umbral { get; private set; }

    public void Actualizar(bool habilitado, int cantidad, int umbral)
    {
        if (cantidad is < 1 or > CantidadMaxima)
        {
            throw new DominioException($"La cantidad por asignación debe estar entre 1 y {CantidadMaxima:N0}.");
        }

        if (umbral < 0 || umbral >= cantidad)
        {
            throw new DominioException("El umbral debe ser menor que la cantidad por asignación (si no, la caja pediría en cada sincronización).");
        }

        Habilitado = habilitado;
        Cantidad = cantidad;
        Umbral = umbral;
    }

    /// <summary>
    /// Valores de fábrica: la caja emite E31, E32 y E34 (notas de crédito por devoluciones) desde el
    /// principio; el resto se habilita cuando se use (las secuencias vencen: no conviene repartir de más).
    /// </summary>
    public static (bool Habilitado, int Cantidad, int Umbral) Predeterminado(TipoComprobanteFiscal tipo) => tipo switch
    {
        TipoComprobanteFiscal.Consumo => (true, 500, 100),
        TipoComprobanteFiscal.CreditoFiscal => (true, 100, 20),
        TipoComprobanteFiscal.NotaCredito => (true, 50, 10),
        _ => (false, 50, 10),
    };
}
