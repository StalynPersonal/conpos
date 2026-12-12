namespace ConPOS.Servidor.Aplicacion.Dtos;

// ---------- Respaldos (flujo 3.23) ----------

/// <param name="Archivo">Nombre relativo a la carpeta de respaldos (por ejemplo "conpos-20261120-230000.dump" o "cajas\caja-2\...").</param>
public sealed record ArchivoRespaldoDto(string Archivo, string Ruta, DateTimeOffset Fecha, long Bytes, int? NumeroCaja = null,
    int? NumeroEnSucursal = null, string? Sucursal = null);

public sealed record ConfiguracionRespaldoDto(
    bool Activo, TimeOnly Hora, string? CarpetaPrincipal, string? CarpetaSecundaria, int DiasRetencion,
    DateTimeOffset? UltimoIntento, DateTimeOffset? UltimoExitoso, string? UltimoArchivo, string? UltimoError);

public sealed record GuardarConfiguracionRespaldoDto(bool Activo, TimeOnly Hora, string? CarpetaPrincipal, string? CarpetaSecundaria, int DiasRetencion);

/// <param name="PgDump">Ruta de pg_dump encontrada; null si PostgreSQL no tiene sus herramientas en este equipo.</param>
public sealed record ResumenRespaldosDto(
    ConfiguracionRespaldoDto Configuracion, string CarpetaEfectiva, string? PgDump, IReadOnlyList<ArchivoRespaldoDto> Servidor, IReadOnlyList<ArchivoRespaldoDto> Cajas);
