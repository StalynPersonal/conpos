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

    /// <summary>
    /// Los que se emiten solo en el panel (nota de débito, compras, gastos menores): no se asignan a cajas; el panel
    /// toma sus números directamente del rango, en orden, con el puntero <see cref="RangoSecuencia.SiguienteLibre"/>.
    /// </summary>
    public static IReadOnlyList<TipoComprobanteFiscal> DelPanel { get; } =
    [
        TipoComprobanteFiscal.NotaDebito, TipoComprobanteFiscal.Compras, TipoComprobanteFiscal.GastosMenores,
    ];

    /// <summary>Los que emite la caja en el POS: son los únicos que se asignan por caja.</summary>
    public static IReadOnlyList<TipoComprobanteFiscal> DeCaja { get; } = [.. Admitidos.Except(DelPanel)];

    public static bool EmiteElPanel(TipoComprobanteFiscal tipo) => DelPanel.Contains(tipo);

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

    /// <summary>
    /// Devuelve al pool el último tramo que se tomó (la cola), al eliminar o reducir una asignación
    /// inactiva que aún no se usó. Solo se admite la cola: números anteriores nunca vuelven.
    /// </summary>
    public void Devolver(long desde, long hasta)
    {
        if (hasta != SiguienteLibre - 1 || desde < Desde || desde > hasta)
        {
            throw new DominioException("Solo se devuelve al pool el último bloque asignado del rango (la cola), sin bloques posteriores.");
        }

        SiguienteLibre = desde;
    }

    /// <summary>
    /// El administrador asignó a mano un tramo que termina en <paramref name="hasta"/>: el reparto contiguo por
    /// puntero (cajas de versiones anteriores que todavía piden solas) sigue después de él, para que nunca
    /// entregue números ya asignados a mano.
    /// </summary>
    public void ReservarHasta(long hasta)
    {
        if (hasta >= SiguienteLibre)
        {
            SiguienteLibre = Math.Min(hasta, Hasta) + 1;
        }
    }

    /// <summary>Sus números sin asignar se anularon ante la DGII: el pool ya no reparte nada de este rango.</summary>
    public void CerrarPool() => SiguienteLibre = Hasta + 1;

    /// <summary>
    /// En un tipo del panel, los números ya tomados por el puntero (emitidos, o anulados al cerrar el pool). Cuentan
    /// como ocupados: no se reparten, no se anulan de nuevo y el rango corregido debe cubrirlos.
    /// </summary>
    public (long Desde, long Hasta)? TomadoPorElPanel =>
        TiposConSecuencia.EmiteElPanel(Tipo) && SiguienteLibre > Desde ? (Desde, SiguienteLibre - 1) : null;

    /// <summary>
    /// Corrige los datos copiados de la autorización de la DGII (un error al digitar). El servicio verifica antes que
    /// el rango nuevo siga cubriendo todo lo ya asignado o anulado y que no se solape con otro del mismo tipo.
    /// </summary>
    public void Corregir(long desde, long hasta, DateOnly vencimiento)
    {
        if (desde < 1 || hasta > NumeroENcf.SecuenciaMaxima)
        {
            throw new DominioException("Las secuencias deben estar entre 1 y 9999999999.");
        }

        if (hasta < desde)
        {
            throw new DominioException("El final del rango no puede ser menor que el inicio.");
        }

        // Si todavía no se tomó nada, el puntero sigue al inicio nuevo: al bajar el "desde" (100–200 → 1–200)
        // los números 1–99 no pueden quedar como "ya emitidos".
        var nadaTomado = SiguienteLibre == Desde;
        if (!nadaTomado && desde < Desde && TiposConSecuencia.EmiteElPanel(Tipo))
        {
            throw new DominioException(
                "Ya se emitieron números de este rango en el panel: no se puede bajar el inicio. Registre los números que faltan como otro rango.");
        }

        Desde = desde;
        Hasta = hasta;
        Vencimiento = vencimiento;
        SiguienteLibre = nadaTomado ? desde : Math.Clamp(SiguienteLibre, desde, hasta + 1);
    }
}

/// <summary>Cálculo de los números de un rango que no están asignados a ninguna caja ni anulados.</summary>
public static class TramosLibres
{
    /// <summary>Tramos de [<paramref name="desde"/>, <paramref name="hasta"/>] que no cubre ninguno de los <paramref name="ocupados"/> (pueden solaparse entre sí).</summary>
    public static IReadOnlyList<(long Desde, long Hasta)> Calcular(long desde, long hasta, IEnumerable<(long Desde, long Hasta)> ocupados)
    {
        var libres = new List<(long Desde, long Hasta)>();
        var siguiente = desde;
        foreach (var (d, h) in ocupados.Where(o => o.Hasta >= desde && o.Desde <= hasta).OrderBy(o => o.Desde))
        {
            if (d > siguiente)
            {
                libres.Add((siguiente, d - 1));
            }

            siguiente = Math.Max(siguiente, h + 1);
            if (siguiente > hasta)
            {
                return libres;
            }
        }

        libres.Add((siguiente, hasta));
        return libres;
    }

    public static long Contar(long desde, long hasta, IEnumerable<(long Desde, long Hasta)> ocupados) =>
        Calcular(desde, hasta, ocupados).Sum(t => t.Hasta - t.Desde + 1);

    /// <summary>
    /// Números ocupados de cada tipo: los bloques de las cajas, los tramos anulados ante la DGII y, en los tipos del
    /// panel, lo que el panel ya tomó de cada rango.
    /// </summary>
    public static ILookup<TipoComprobanteFiscal, (long Desde, long Hasta)> OcupadosPorTipo(
        IEnumerable<RangoSecuencia> rangos, IEnumerable<AsignacionSecuencia> asignaciones, IEnumerable<AnulacionSecuencia> anulaciones) =>
        asignaciones.Select(a => (a.Tipo, Tramo: (a.Desde, a.Hasta)))
            .Concat(anulaciones.Select(a => (a.Tipo, Tramo: (a.Desde, a.Hasta))))
            .Concat(rangos.Where(r => r.TomadoPorElPanel is not null).Select(r => (r.Tipo, Tramo: r.TomadoPorElPanel!.Value)))
            .ToLookup(x => x.Tipo, x => x.Tramo);

    /// <summary>Cuántos números de [desde, hasta] caen dentro de los tramos dados (que no se solapan entre sí).</summary>
    public static long Superpuestos(long desde, long hasta, IEnumerable<(long Desde, long Hasta)> tramos) =>
        tramos.Sum(t => Math.Max(0, Math.Min(hasta, t.Hasta) - Math.Max(desde, t.Desde) + 1));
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

    /// <summary>Creada a mano en el panel: la caja todavía no la recibe; se puede editar o eliminar antes de activarla.</summary>
    Inactiva = 5,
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

    /// <summary>
    /// Bloque creado a mano desde el panel (no por una solicitud de la caja): nace <see cref="EstadoAsignacion.Inactiva"/>.
    /// Mientras esté inactiva se puede editar o eliminar; la caja no la recibe hasta que se active.
    /// </summary>
    public static AsignacionSecuencia Manual(Guid solicitudId, RangoSecuencia rango, Guid terminalId, long desde, long hasta, DateTimeOffset ahora)
    {
        var asignacion = new AsignacionSecuencia(solicitudId, rango, terminalId, desde, hasta, ahora);
        asignacion.Estado = EstadoAsignacion.Inactiva;
        return asignacion;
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

        if (Estado == EstadoAsignacion.Inactiva)
        {
            throw new DominioException("La secuencia está inactiva: actívela antes de que la caja la use.");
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

    /// <summary>El administrador activa un bloque creado a mano: la caja lo recibe y empieza a usarlo al sincronizar.</summary>
    public void Activar()
    {
        if (Estado != EstadoAsignacion.Inactiva)
        {
            throw new DominioException("Solo se activa un bloque inactivo.");
        }

        Estado = EstadoAsignacion.Activa;
    }

    /// <summary>
    /// Separa del final del bloque las últimas <paramref name="cantidad"/> secuencias aún no usadas para
    /// moverlas a otra caja: baja <see cref="Hasta"/> y devuelve el tramo recortado. Los números no vuelven
    /// al pool, pasan contiguos de una caja a otra. Debe quedar al menos una secuencia en el origen.
    /// </summary>
    public (long Desde, long Hasta) RecortarRestantes(long cantidad)
    {
        if (Estado is not (EstadoAsignacion.Activa or EstadoAsignacion.Inactiva))
        {
            throw new DominioException("Solo se mueven restantes de un bloque activo o inactivo.");
        }

        if (cantidad < 1)
        {
            throw new DominioException("La cantidad a mover debe ser mayor que cero.");
        }

        if (cantidad > RestantesConocidas)
        {
            throw new DominioException($"El bloque solo tiene {RestantesConocidas:N0} secuencia(s) sin usar.");
        }

        var desde = Hasta - cantidad + 1;
        if (desde <= Desde)
        {
            throw new DominioException("Debe quedar al menos una secuencia en la caja de origen.");
        }

        var tramo = (desde, Hasta);
        Hasta = desde - 1;
        RevisarAgotada();
        return tramo;
    }

    /// <summary>
    /// Redefine el tramo [<paramref name="desde"/>, <paramref name="hasta"/>] de un bloque que el administrador
    /// asigna a mano (flujo editable de "Cajas y comprobantes"). Si la caja ya usó números, el inicio no se
    /// mueve y el final no puede bajar de lo ya consumido: solo se amplía o recorta la cola sin usar. El rango
    /// aporta el vencimiento; el no-solape con otras cajas lo valida el servicio.
    /// </summary>
    public void Redefinir(RangoSecuencia rango, long desde, long hasta, DateTimeOffset ahora)
    {
        if (Estado is not (EstadoAsignacion.Activa or EstadoAsignacion.Agotada or EstadoAsignacion.Inactiva))
        {
            throw new DominioException("Solo se edita la secuencia de un bloque activo, agotado o inactivo.");
        }

        if (rango.Tipo != Tipo)
        {
            throw new DominioException("La secuencia debe pertenecer a un rango del mismo tipo de comprobante.");
        }

        if (desde < rango.Desde || hasta > rango.Hasta || hasta < desde)
        {
            throw new DominioException("La secuencia no pertenece al rango autorizado.");
        }

        if (UltimaUsada is not null || UltimaReportada is not null)
        {
            if (desde != Desde)
            {
                throw new DominioException("La caja ya emitió comprobantes de este bloque: no se puede cambiar el número inicial.");
            }

            if (hasta < UltimoConocido)
            {
                throw new DominioException($"La caja ya usó hasta el {UltimoConocido:N0}: el final no puede ser menor.");
            }
        }

        RangoId = rango.Id;
        Desde = desde;
        Hasta = hasta;
        Vencimiento = rango.Vencimiento;
        AsignadaEn = ahora;
        if (Estado == EstadoAsignacion.Agotada)
        {
            Estado = EstadoAsignacion.Activa;
        }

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
