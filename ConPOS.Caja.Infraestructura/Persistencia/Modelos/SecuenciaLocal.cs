using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Caja.Infraestructura.Persistencia.Modelos;

/// <summary>
/// Bloque de e-NCF asignado a esta caja por el servidor. La caja es dueña del consumo: cada venta toma
/// <see cref="Siguiente"/> y lo avanza en la misma transacción. El servidor nunca lo retrocede.
/// </summary>
public sealed class SecuenciaLocal
{
    /// <summary>Id de la asignación en el servidor.</summary>
    public Guid Id { get; set; }

    public TipoComprobanteFiscal Tipo { get; set; }
    public long Desde { get; set; }
    public long Hasta { get; set; }

    /// <summary>Próximo número a usar (Hasta + 1 cuando se agotó).</summary>
    public long Siguiente { get; set; }

    public DateOnly Vencimiento { get; set; }
    public DateTimeOffset RecibidaEn { get; set; }

    public long Restantes => Hasta - Siguiente + 1;
}
