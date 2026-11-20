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
    bool TienePin);

public sealed record RolDto(
    Guid Id,
    string Nombre,
    string? Descripcion,
    IReadOnlyList<string> Permisos,
    bool EsSistema);

public sealed record CrearUsuarioDto(
    string NombreUsuario,
    string NombreCompleto,
    string Contrasena,
    Guid RolId,
    string? Pin);
