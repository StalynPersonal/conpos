using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Promociones (fase 15): se administran en el panel y se replican a las cajas, que las aplican al vender.</summary>
public interface IPromocionService
{
    Task<IReadOnlyList<PromocionDto>> ListarAsync(bool incluirInactivas, CancellationToken cancellationToken);

    Task<PromocionDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Promociones activas que alcanzan al producto (por el producto, su categoría o su marca; incluye las de factura).</summary>
    Task<IReadOnlyList<PromocionDto>> ListarDeProductoAsync(Guid productoId, CancellationToken cancellationToken);

    Task<GuardadoPromocionDto> CrearAsync(DatosPromocion datos, CancellationToken cancellationToken);

    Task<GuardadoPromocionDto> ActualizarAsync(Guid id, DatosPromocion datos, CancellationToken cancellationToken);

    /// <summary>Una promoción con ventas no se borra: se desactiva.</summary>
    Task CambiarEstadoAsync(Guid id, bool activa, CancellationToken cancellationToken);

    /// <summary>Copia inactiva con "(copia)" en el nombre, para armar otra parecida.</summary>
    Task<Guid> DuplicarAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// "Si vendo esto, cuánto cobra": el mismo motor que usa la caja. Con <paramref name="borrador"/> se simula solo esa
    /// promoción (en un momento dentro de su vigencia); sin él, todas las activas ahora.
    /// </summary>
    Task<ResultadoSimulacionDto> SimularAsync(DatosPromocion? borrador, IReadOnlyList<LineaSimulacionDto> lineas, Guid? listaClienteId, CancellationToken cancellationToken);
}
