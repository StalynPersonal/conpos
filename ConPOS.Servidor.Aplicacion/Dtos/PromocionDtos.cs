using ConPOS.Comun.Dominio.Promociones;

namespace ConPOS.Servidor.Aplicacion.Dtos;

public sealed record ReglaPromocionDto(AlcancePromocion Alcance, Guid ReferenciaId, string Nombre, decimal? Precio, decimal Cantidad, bool Excluir);

/// <param name="Resumen">Texto corto del beneficio: "3x2", "10 %", "A 1,099.00", "Paquete a 1,200.00"...</param>
/// <param name="VigenteAhora">Activa y dentro de sus fechas, días y horario en este momento.</param>
public sealed record PromocionDto(
    Guid Id,
    string Nombre,
    TipoPromocion Tipo,
    string Resumen,
    DatosPromocion Datos,
    IReadOnlyList<ReglaPromocionDto> Reglas,
    bool Activa,
    bool VigenteAhora);

/// <param name="Avisos">Productos que quedarían por debajo de su costo promedio (se guarda igual: a veces es intencional).</param>
public sealed record GuardadoPromocionDto(Guid Id, IReadOnlyList<string> Avisos);

/// <param name="Cantidad">En la unidad base del producto.</param>
public sealed record LineaSimulacionDto(Guid ProductoId, decimal Cantidad);

public sealed record LineaSimuladaDto(string Codigo, string Producto, decimal Cantidad, decimal Importe, decimal Descuento, string? Promocion, decimal Total);

public sealed record ResultadoSimulacionDto(
    IReadOnlyList<LineaSimuladaDto> Lineas, decimal Importe, decimal Descuento, decimal Total, string? PromocionFactura, decimal DescuentoFactura);
