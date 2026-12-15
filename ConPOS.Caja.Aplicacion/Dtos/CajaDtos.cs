namespace ConPOS.Caja.Aplicacion.Dtos;

public sealed record ConfiguracionCajaDto(
    Guid TerminalId,
    int NumeroCaja,
    string EmpresaNombre,
    string EmpresaRnc,
    Guid SucursalId,
    string SucursalNombre,
    string UrlServidor,
    DateTimeOffset RegistradaEn,
    Guid AlmacenId,
    string? EmpresaDireccion = null,
    string? EmpresaTelefono = null,
    string? EmpresaCorreo = null,
    string? SucursalDireccion = null,
    string? SucursalTelefono = null,
    string? SucursalCorreo = null,
    DateTimeOffset? RestauradaEn = null,
    string CodigoCaja = "",
    ConPOS.Comun.Dominio.Terminales.ModoPos ModoPos = ConPOS.Comun.Dominio.Terminales.ModoPos.Clasico);

public sealed record UsuarioLocalDto(
    Guid Id,
    string NombreUsuario,
    string NombreCompleto,
    string HashContrasena,
    bool Activo,
    string Rol,
    IReadOnlyList<string> Permisos,
    decimal? DescuentoMaximo = null);

public sealed record SesionUsuario(
    Guid UsuarioId,
    string NombreUsuario,
    string NombreCompleto,
    string Rol,
    IReadOnlySet<string> Permisos,
    DateTimeOffset IniciadaEn,
    decimal? DescuentoMaximo = null);

/// <param name="DescuentoRetirado">
/// Al subir la cantidad de una línea con descuento autorizado por PIN, el descuento se quitó: este es su porcentaje,
/// para volver a pedir el PIN (un supervisor autorizó el descuento para la cantidad de antes, no para más).
/// </param>
public sealed record ResultadoOperacion(bool Exitoso, string? Error, decimal? DescuentoRetirado = null)
{
    public static ResultadoOperacion Ok() => new(true, null);
    public static ResultadoOperacion Falla(string error) => new(false, error);
}

/// <summary>Respuesta del servidor: el valor, o el mensaje de error para mostrar al usuario.</summary>
/// <param name="NoAutorizado">El servidor rechazó el token (401): hay que pedir uno nuevo.</param>
public sealed record ResultadoServidor<T>(T? Valor, string? Error, bool NoAutorizado = false, bool NoEncontrado = false) where T : class
{
    public bool Exitoso => Valor is not null;
}
