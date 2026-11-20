using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Inventario;

/// <summary>
/// Saldo confirmado de un producto en un almacén (suma de sus movimientos) y su costo promedio ponderado.
/// Se actualiza en la misma transacción que cada movimiento. Puede quedar negativa: las cajas venden
/// sin conexión y no se bloquea una venta por un stock desactualizado.
/// </summary>
public sealed class Existencia : EntidadSincronizable, INoAuditable
{
    private const int DecimalesCosto = 4;

    private Existencia() { }

    public Existencia(Guid productoId, Guid almacenId)
    {
        ProductoId = Guardia.Id(productoId, "El producto");
        AlmacenId = Guardia.Id(almacenId, "El almacén");
    }

    public Guid ProductoId { get; private set; }
    public Guid AlmacenId { get; private set; }
    public decimal Cantidad { get; private set; }
    public decimal CostoPromedio { get; private set; }

    public decimal Valor => decimal.Round(Cantidad * CostoPromedio, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Aplica el movimiento: las entradas con costo recalculan el promedio ponderado; las salidas
    /// salen al costo promedio vigente (que queda guardado en el movimiento).
    /// </summary>
    public void Aplicar(MovimientoInventario movimiento)
    {
        if (movimiento.ProductoId != ProductoId || movimiento.AlmacenId != AlmacenId)
        {
            throw new DominioException("El movimiento no corresponde a esta existencia.");
        }

        decimal costoMovimiento;
        if (movimiento.EsEntrada)
        {
            costoMovimiento = movimiento.TraeCosto ? movimiento.CostoUnitario : CostoPromedio;
            if (movimiento.TraeCosto)
            {
                CostoPromedio = Cantidad <= 0
                    ? movimiento.CostoUnitario
                    : decimal.Round((Cantidad * CostoPromedio + movimiento.Cantidad * movimiento.CostoUnitario) / (Cantidad + movimiento.Cantidad),
                        DecimalesCosto, MidpointRounding.AwayFromZero);
            }

            Cantidad += movimiento.Cantidad;
        }
        else
        {
            costoMovimiento = CostoPromedio;
            Cantidad -= movimiento.Cantidad;
        }

        movimiento.RegistrarResultado(costoMovimiento, Cantidad, CostoPromedio);
    }
}
