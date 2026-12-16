using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Servidor.Aplicacion.Dtos;

/// <summary>Resumen de un turno para la lista de cuadres del panel.</summary>
public sealed record CuadreResumenDto(
    Guid TurnoId,
    long NumeroTurno,
    int NumeroCaja,
    Guid SucursalId,
    string Sucursal,
    string Cajero,
    DateTimeOffset Apertura,
    DateTimeOffset? Cierre,
    EstadoTurno Estado,
    decimal TotalVendido,
    decimal EfectivoEsperado,
    decimal? Diferencia);

/// <summary>Una forma de pago del cuadre: lo esperado, lo que declaró el cajero y lo que contó quien cuadra.</summary>
/// <param name="FormaPagoId">Forma del catálogo; null en cuadres anteriores al catálogo (= forma base del tipo).</param>
public sealed record CuadreMetodoDto(
    MetodoPago Metodo, decimal Esperado, decimal Declarado, decimal? Contado, decimal? Diferencia, Guid? FormaPagoId = null, string? Nombre = null)
{
    public Guid Forma => FormaPago.FormaDe(FormaPagoId, Metodo);

    public string NombreForma => FormaPago.NombreDe(Nombre, Metodo);
}

/// <summary>Detalle de un turno para conciliarlo (o ver un cuadre ya hecho).</summary>
public sealed record CuadreDetalleDto(
    Guid TurnoId,
    long NumeroTurno,
    int NumeroCaja,
    string Sucursal,
    string Cajero,
    DateTimeOffset Apertura,
    DateTimeOffset? Cierre,
    EstadoTurno Estado,
    string? CuadradoPor,
    DateTimeOffset? CuadradoEn,
    string? MotivoDiferencia,
    IReadOnlyList<CuadreMetodoDto> Metodos,
    IReadOnlyList<DenominacionCuadreDto> Denominaciones);

public sealed record DenominacionCuadreDto(decimal Valor, int Cantidad);

/// <summary>Lo que la persona autorizada contó por forma de pago al cuadrar.</summary>
/// <param name="FormaPagoId">Forma de pago del renglón del cuadre (el cuadre es por forma).</param>
public sealed record ConteoCuadreDto(Guid FormaPagoId, decimal Contado);
