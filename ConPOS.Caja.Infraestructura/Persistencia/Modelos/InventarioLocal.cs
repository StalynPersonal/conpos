using ConPOS.Comun.Dominio.Inventario;

namespace ConPOS.Caja.Infraestructura.Persistencia.Modelos;

/// <summary>Última existencia confirmada por el servidor para un producto en el almacén de la caja.</summary>
public sealed class ExistenciaConocida
{
    public Guid ProductoId { get; set; }
    public Guid AlmacenId { get; set; }
    public decimal CantidadServidor { get; set; }
    public long VersionServidor { get; set; }
    public DateTimeOffset ActualizadaEn { get; set; }
}

/// <summary>Movimiento hecho en esta caja (ej. una venta). Pendiente hasta que el servidor lo confirme.</summary>
public sealed class MovimientoInventarioLocal
{
    public Guid Id { get; set; }
    public Guid ProductoId { get; set; }
    public Guid AlmacenId { get; set; }
    public TipoMovimiento Tipo { get; set; }
    public decimal Cantidad { get; set; }
    public string Referencia { get; set; } = string.Empty;
    public string? Usuario { get; set; }
    public DateTimeOffset Fecha { get; set; }
    public bool Sincronizado { get; set; }
    public DateTimeOffset? SincronizadoEn { get; set; }

    /// <summary>Línea del kit que originó este movimiento de componente (fase 16); null en productos simples.</summary>
    public Guid? OrigenLineaId { get; set; }
}
