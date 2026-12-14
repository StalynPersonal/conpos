using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Terminales;

namespace ConPOS.Servidor.Aplicacion.Dtos;

// ---------- Panel (administración fiscal) ----------

public sealed record RegistrarRangoDto(TipoComprobanteFiscal Tipo, long Desde, long Hasta, DateOnly Vencimiento);

/// <param name="Usadas">Confirmadas: ventas recibidas con un e-NCF del rango.</param>
public sealed record RangoDto(
    Guid Id,
    TipoComprobanteFiscal Tipo,
    long Desde,
    long Hasta,
    DateOnly Vencimiento,
    long Cantidad,
    long Asignadas,
    long Disponibles,
    long Usadas,
    string Estado)
{
    public decimal PorcentajeConsumo => Cantidad == 0 ? 0 : Math.Round(100m * Usadas / Cantidad, 1);
}

public sealed record AsignacionDto(
    Guid Id,
    int NumeroCaja,
    Guid TerminalId,
    TipoComprobanteFiscal Tipo,
    long Desde,
    long Hasta,
    DateOnly Vencimiento,
    DateTimeOffset AsignadaEn,
    EstadoAsignacion Estado,
    long Usadas,
    long? UltimaUsada,
    long? UltimaReportada,
    long Restantes,
    long? Inciertas,
    long? AnularDesde,
    long? AnularHasta,
    DateTimeOffset? ConciliadaEn,
    string? ConciliadaPor,
    Guid? AnulacionId = null,
    EstadoTerminal EstadoCaja = EstadoTerminal.Activa);

/// <summary>Alta manual de un bloque para una caja (nace inactivo). <paramref name="Cantidad"/> números del siguiente tramo libre del tipo.</summary>
public sealed record CrearAsignacionManualDto(TipoComprobanteFiscal Tipo, Guid TerminalId, int Cantidad);

/// <summary>Cambia la cantidad de un bloque inactivo (equivale a eliminarlo y volver a crearlo).</summary>
public sealed record EditarAsignacionDto(Guid AsignacionId, int Cantidad);

/// <summary>Mueve las últimas <paramref name="Cantidad"/> secuencias sin usar de un bloque a otra caja (bloque inactivo en destino).</summary>
public sealed record MoverRestantesDto(Guid AsignacionId, Guid TerminalDestinoId, long Cantidad);

/// <summary>Un tipo de comprobante de una caja con sus bloques asignados (vista por caja del panel).</summary>
/// <param name="CantidadSugerida">Tamaño de bloque que aplica a la caja para este tipo (para prellenar al asignar).</param>
public sealed record ComprobanteCajaDto(
    TipoComprobanteFiscal Tipo,
    bool Habilitado,
    int CantidadSugerida,
    IReadOnlyList<AsignacionDto> Bloques);

/// <param name="TerminalId">Null: valor general. Con caja: reemplaza al general solo para esa caja.</param>
public sealed record ParametroSecuenciaDto(
    TipoComprobanteFiscal Tipo,
    Guid? TerminalId,
    int? NumeroCaja,
    bool Habilitado,
    int Cantidad,
    int Umbral,
    bool EsPredeterminado);

public sealed record GuardarParametroSecuenciaDto(TipoComprobanteFiscal Tipo, Guid? TerminalId, bool Habilitado, int Cantidad, int Umbral);

public enum NivelAlerta
{
    Advertencia = 1,
    Error = 2,
}

public sealed record AlertaSecuenciaDto(NivelAlerta Nivel, string Mensaje);

// ---------- Caja ----------

/// <param name="UltimaUsada">Último número que el servidor sabe usado (confirmado o informado en el latido).</param>
public sealed record AsignacionCajaDto(Guid Id, TipoComprobanteFiscal Tipo, long Desde, long Hasta, DateOnly Vencimiento, long? UltimaUsada = null);

public sealed record ParametroCajaDto(TipoComprobanteFiscal Tipo, bool Habilitado, int Cantidad, int Umbral);

public sealed record SecuenciasCajaDto(
    IReadOnlyList<AsignacionCajaDto> Asignaciones, IReadOnlyList<ParametroCajaDto> Parametros, Comun.Dominio.Sincronizacion.UltimosNumerosCaja? UltimosNumeros = null);

public sealed record SolicitudSecuenciaDto(Guid SolicitudId, TipoComprobanteFiscal Tipo, long Restantes);

public sealed record ResultadoSolicitudDto(AsignacionCajaDto? Asignacion, string? Error);

public sealed record ConsumoSecuenciaDto(Guid AsignacionId, long UltimaUsada);
