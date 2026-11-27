namespace ConPOS.Comun.Contratos.Sincronizacion;

/// <summary>Promoción replicada a las cajas (fase 15): la caja la aplica sola al vender, también sin conexión.</summary>
public sealed record PromocionSync(
    Guid Id,
    string Nombre,
    int Tipo,
    DateOnly Desde,
    DateOnly? Hasta,
    int DiasSemana,
    TimeOnly? HoraDesde,
    TimeOnly? HoraHasta,
    IReadOnlyList<Guid> ListasPrecio,
    IReadOnlyList<Guid> Sucursales,
    int Prioridad,
    decimal? TopePorVenta,
    decimal? Porcentaje,
    int? LleveN,
    int? PagueM,
    decimal? PrecioPaquete,
    decimal? MontoMinimo,
    decimal? DescuentoMonto,
    IReadOnlyList<ReglaPromocionSync> Reglas,
    bool Activa,
    long ChangeVersion,
    bool Eliminado);

public sealed record ReglaPromocionSync(int Alcance, Guid ReferenciaId, decimal? Precio, decimal Cantidad, bool Excluir);
