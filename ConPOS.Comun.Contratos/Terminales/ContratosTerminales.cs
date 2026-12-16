namespace ConPOS.Comun.Contratos.Terminales;

/// <summary>POST /api/terminales/registrar — la caja nueva se registra con un código de un solo uso.</summary>
public sealed record RegistrarTerminalRequest(
    Guid TerminalId,
    string CodigoRegistro,
    string NombreEquipo,
    string VersionApp);

/// <param name="Secreto">Credencial de la caja. Se entrega una sola vez; la caja la guarda protegida.</param>
public sealed record RegistrarTerminalResponse(
    Guid TerminalId,
    int Numero,
    string Secreto,
    ConfiguracionTerminalResponse Configuracion);

/// <summary>POST /api/terminales/token</summary>
public sealed record TokenTerminalRequest(Guid TerminalId, string Secreto, string VersionApp);

public sealed record TokenTerminalResponse(string Token, DateTimeOffset ExpiraEn);

/// <summary>GET /api/terminales/configuracion — datos que la caja necesita para trabajar sin conexión.</summary>
public sealed record ConfiguracionTerminalResponse(
    EmpresaResponse Empresa,
    SucursalResponse Sucursal,
    int NumeroCaja,
    string CodigoCaja,
    Guid AlmacenId,
    IReadOnlyList<RolCajaResponse> Roles,
    IReadOnlyList<UsuarioCajaResponse> Usuarios,
    ParametrosCajaResponse? Parametros = null,
    int ModoPos = 1);

/// <summary>Parámetros de operación que fija el servidor para todas las cajas (panel > Configuración).</summary>
public sealed record ParametrosCajaResponse(
    decimal ToleranciaCierre, bool PermitirExistenciaNegativa, bool PrecioIncluyeItbis = true, bool MostrarEsperadoCierre = false,
    ProgramaPuntosResponse? Puntos = null);

/// <summary>Programa de puntos de fidelidad (panel > Configuración).</summary>
public sealed record ProgramaPuntosResponse(
    bool Activo, decimal MontoPorPunto, int PuntosPorMonto, decimal ValorPunto, int MinimoCanje, int MesesVencimiento);

public sealed record EmpresaResponse(
    string Nombre,
    string Rnc,
    string? NombreComercial,
    string? Direccion,
    string? Telefono,
    string? Correo = null);

public sealed record SucursalResponse(Guid Id, string Nombre, string? Direccion, string? Telefono = null, string? Correo = null);

public sealed record RolCajaResponse(
    Guid Id,
    string Nombre,
    IReadOnlyList<string> Permisos,
    long ChangeVersion,
    bool Eliminado);

/// <summary>Incluye el hash de la contraseña (nunca la contraseña) para el login sin conexión.</summary>
public sealed record UsuarioCajaResponse(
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
