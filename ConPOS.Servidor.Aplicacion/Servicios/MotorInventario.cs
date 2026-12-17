using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Aplica un movimiento a su existencia. Debe llamarse dentro de una transacción (ITransaccion):
/// bloquea la existencia, verifica que el movimiento no se haya aplicado ya y actualiza saldo y costo.
/// </summary>
public sealed class MotorInventario(IInventarioRepository inventario, IProductoRepository productos)
{
    /// <returns>La existencia actualizada, o <c>null</c> si el movimiento ya existía (reenvío).</returns>
    public async Task<Existencia?> AplicarAsync(MovimientoInventario movimiento, CancellationToken cancellationToken)
    {
        // Un kit no tiene existencia propia (fase 16): ni compras, ni ajustes, ni conteos, ni transferencias.
        if (await productos.EsKitAsync(movimiento.ProductoId, cancellationToken))
        {
            throw new DominioException("El producto es un kit: no lleva inventario propio. Se mueven sus componentes.");
        }

        // Un servicio tampoco: la venta y la devolución lo saltan; compras, ajustes, conteos y transferencias lo rechazan.
        if (await productos.EsServicioAsync(movimiento.ProductoId, cancellationToken))
        {
            throw new DominioException("El producto es un servicio: no lleva inventario.");
        }

        // Primero el bloqueo: serializa los movimientos del mismo producto y almacén,
        // así la verificación de duplicado tampoco tiene carreras.
        var existencia = await inventario.ObtenerParaActualizarAsync(movimiento.ProductoId, movimiento.AlmacenId, cancellationToken);
        if (await inventario.ExisteMovimientoAsync(movimiento.Id, cancellationToken))
        {
            return null;
        }

        existencia.Aplicar(movimiento);
        inventario.AgregarMovimiento(movimiento);
        return existencia;
    }
}
