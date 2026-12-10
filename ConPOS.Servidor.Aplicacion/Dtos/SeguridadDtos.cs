namespace ConPOS.Servidor.Aplicacion.Dtos;

public sealed record ConfiguracionInicialDto(
    string EmpresaNombre,
    string Rnc,
    string? NombreComercial,
    string? Direccion,
    string? Telefono,
    string SucursalNombre,
    string AdminNombreCompleto,
    string AdminUsuario,
    string AdminContrasena);

public sealed record UsuarioAutenticadoDto(
    Guid Id,
    string NombreUsuario,
    string NombreCompleto,
    string Rol,
    IReadOnlyList<string> Permisos);

public sealed record UsuarioDto(
    Guid Id,
    string NombreUsuario,
    string NombreCompleto,
    Guid RolId,
    string Rol,
    bool Activo,
    bool TienePin,
    DateTimeOffset CreadoEn,
    decimal? DescuentoMaximo = null);

/// <param name="Usuarios">Cuántos usuarios (activos o no) tienen el rol: con alguno no se puede borrar.</param>
public sealed record RolDto(
    Guid Id,
    string Nombre,
    string? Descripcion,
    IReadOnlyList<string> Permisos,
    bool EsSistema,
    int Usuarios = 0);

public sealed record GuardarRolDto(string Nombre, string? Descripcion, IReadOnlyList<string> Permisos);

/// <param name="NuevoPin">Vacío: se conserva el PIN actual (o ninguno).</param>
/// <param name="QuitarPin">Quita el PIN de supervisor.</param>
/// <param name="NuevaContrasena">Vacía: se conserva la contraseña actual.</param>
public sealed record EditarUsuarioDto(
    string NombreCompleto,
    Guid RolId,
    string? NuevoPin,
    bool QuitarPin,
    string? NuevaContrasena,
    decimal? DescuentoMaximo = null);

public sealed record CrearUsuarioDto(
    string NombreUsuario,
    string NombreCompleto,
    string Contrasena,
    Guid RolId,
    string? Pin,
    decimal? DescuentoMaximo = null);

/// <summary>Datos del usuario con la sesión abierta en el panel (su usuario no se puede cambiar).</summary>
public sealed record MiCuentaDto(string NombreUsuario, string NombreCompleto, string Rol);

public sealed record CambiarMisDatosDto(string NombreCompleto);

public sealed record CambiarMiContrasenaDto(string ContrasenaActual, string ContrasenaNueva);
