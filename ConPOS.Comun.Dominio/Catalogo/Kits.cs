using System.Security.Cryptography;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Catalogo;

/// <summary>
/// Componente de un kit (fase 16): cuántas unidades base del componente lleva una unidad del kit.
/// Ej.: "Kit de plomería" = 2 tubos + 4 codos + 1 pegamento.
/// </summary>
public sealed class ComponenteKit : EntidadSincronizable
{
    private ComponenteKit() { }

    internal ComponenteKit(Guid kitId, Guid componenteId, decimal cantidad)
    {
        KitId = kitId;
        ComponenteId = Guardia.Id(componenteId, "El componente del kit");
        Actualizar(cantidad);
    }

    private ComponenteKit(Guid id) : base(id) { }

    public Guid KitId { get; private set; }
    public Guid ComponenteId { get; private set; }

    /// <summary>En la unidad base del componente, por cada unidad base del kit.</summary>
    public decimal Cantidad { get; private set; }

    internal void Actualizar(decimal cantidad) =>
        Cantidad = cantidad > 0 ? cantidad : throw new DominioException("La cantidad de cada componente debe ser mayor que cero.");

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static ComponenteKit Replicar(Guid id, Guid kitId, Guid componenteId, decimal cantidad, long version, bool eliminado)
    {
        var componente = new ComponenteKit(id) { KitId = kitId, ComponenteId = componenteId, Cantidad = cantidad };
        componente.EstablecerVersionReplicada(version, eliminado);
        return componente;
    }
}

public sealed record DatosComponente(Guid ComponenteId, decimal Cantidad);

/// <summary>Reglas de inventario de los kits que comparten la caja y el servidor.</summary>
public static class InventarioKits
{
    /// <summary>
    /// Id del movimiento de un componente al vender (o devolver) un kit. Es determinístico: la caja y el servidor
    /// calculan el mismo, así reenviar la venta no duplica el movimiento (como el Id de la línea en los productos simples).
    /// </summary>
    public static Guid IdMovimiento(Guid lineaId, Guid componenteId)
    {
        Span<byte> datos = stackalloc byte[32];
        lineaId.TryWriteBytes(datos[..16]);
        componenteId.TryWriteBytes(datos[16..]);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(datos, hash);
        var bytes = hash[..16].ToArray();
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x80);   // versión 8 (UUID "personalizado")
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);   // variante RFC 4122
        return new Guid(bytes);
    }

    /// <summary>Unidades del kit que alcanzan con la existencia de sus componentes (el menor cociente, sin fracciones).</summary>
    public static decimal Disponible(IEnumerable<(decimal Existencia, decimal CantidadPorKit)> componentes)
    {
        var lista = componentes.ToList();
        return lista.Count == 0 ? 0 : lista.Min(c => Math.Floor(c.Existencia / c.CantidadPorKit));
    }
}
