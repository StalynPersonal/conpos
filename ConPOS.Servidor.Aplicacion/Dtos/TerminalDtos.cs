using ConPOS.Comun.Dominio.Terminales;

namespace ConPOS.Servidor.Aplicacion.Dtos;

public sealed record TerminalDto(
    Guid Id,
    int Numero,
    string NombreEquipo,
    string Sucursal,
    string VersionApp,
    EstadoTerminal Estado,
    DateTimeOffset RegistradaEn,
    DateTimeOffset? UltimaConexion,
    DateTimeOffset? UltimaSincronizacion = null,
    int OperacionesPendientes = 0,
    int? DesfaseRelojSegundos = null,
    long? DiscoLibreMb = null,
    bool HayHuecoSecuencia = false,
    int OperacionesRechazadas = 0,
    Guid SucursalId = default,
    ModoPos ModoPos = ModoPos.Clasico,
    int NumeroEnSucursal = 0,
    string? RegistradaPor = null);

public sealed record CodigoRegistroDto(string Codigo, string Sucursal, int NumeroCaja, DateTimeOffset ExpiraEn);

/// <summary>Un número de caja que se puede elegir al registrar en una sucursal (ordenados: el menor primero).</summary>
/// <param name="Reutilizada">true si ese número ya existió (caja dada de baja) y al reusarlo continúa su numeración; false si es nuevo.</param>
public sealed record NumeroCajaDisponibleDto(int Numero, bool Reutilizada);

public sealed record SucursalDto(Guid Id, string Nombre, string? Direccion, string? Telefono = null, string? Correo = null);

public sealed record EmpresaDto(string Nombre, string Rnc, string? NombreComercial, string? Direccion, string? Telefono, string? Correo = null);

public sealed record RegistrarTerminalDto(Guid TerminalId, string CodigoRegistro, string NombreEquipo, string VersionApp);

public sealed record TerminalRegistradaDto(Guid TerminalId, int Numero, string Secreto, ConfiguracionTerminalDto Configuracion);

public sealed record TerminalAutenticadaDto(Guid TerminalId, int Numero, Guid SucursalId);

public sealed record ConfiguracionTerminalDto(
    EmpresaDto Empresa,
    SucursalDto Sucursal,
    int NumeroCaja,
    string CodigoCaja,
    Guid AlmacenId,
    IReadOnlyList<RolReplicaDto> Roles,
    IReadOnlyList<UsuarioReplicaDto> Usuarios,
    ParametrosCajasDto? Parametros = null,
    ModoPos ModoPos = ModoPos.Clasico);

public sealed record RolReplicaDto(Guid Id, string Nombre, IReadOnlyList<string> Permisos, long ChangeVersion, bool Eliminado);

public sealed record UsuarioReplicaDto(
    Guid Id,
    string NombreUsuario,
    string NombreCompleto,
    string HashContrasena,
    string? HashPin,
    Guid RolId,
    bool Activo,
    long ChangeVersion,
    bool Eliminado,
    decimal? DescuentoMaximo = null);

public sealed record LicenciaDto(
    bool Cargada,
    string? Cliente,
    string? Rnc,
    int Cajas,
    int CajasEnUso,
    DateOnly? VenceEn,
    bool Vigente,
    bool RncCoincide = true);
