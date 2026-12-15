using ConPOS.Comun.Dominio.Licencias;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

public sealed record UsuarioActualInfo(string? Usuario, Guid? TerminalId);

/// <summary>Quién está haciendo la operación (usuario del panel o caja autenticada). Lo implementa la presentación.</summary>
public interface IUsuarioActual
{
    Task<UsuarioActualInfo> ObtenerAsync(CancellationToken cancellationToken);
}

/// <summary>Lectura y guardado del archivo de licencia (lo implementa Infraestructura).</summary>
public interface IProveedorLicencia
{
    DatosLicencia? ObtenerActual();

    /// <summary>Valida la firma sin guardar nada. Lanza DominioException si no es válida.</summary>
    DatosLicencia Verificar(string contenido);

    /// <summary>Valida la firma y guarda la licencia. Lanza DominioException si no es válida.</summary>
    Task<DatosLicencia> GuardarAsync(string contenido, CancellationToken cancellationToken);
}

public interface IConfiguracionInicialService
{
    Task<bool> EstaConfiguradoAsync(CancellationToken cancellationToken);
    Task ConfigurarAsync(ConfiguracionInicialDto dto, CancellationToken cancellationToken);
}

public interface IAutenticacionService
{
    /// <summary>Devuelve el usuario si las credenciales son válidas y está activo; si no, <c>null</c>.</summary>
    Task<UsuarioAutenticadoDto?> AutenticarAsync(string nombreUsuario, string contrasena, CancellationToken cancellationToken);

    /// <summary>Datos actuales de un usuario con sesión abierta; <c>null</c> si ya no existe o fue desactivado.</summary>
    Task<UsuarioAutenticadoDto?> VigenteAsync(Guid usuarioId, CancellationToken cancellationToken);
}

public interface IUsuarioService
{
    Task<IReadOnlyList<UsuarioDto>> ListarAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<RolDto>> ListarRolesAsync(CancellationToken cancellationToken);
    Task<UsuarioDto> CrearAsync(CrearUsuarioDto dto, CancellationToken cancellationToken);

    /// <summary>Nombre, rol, PIN y contraseña (lo vacío se conserva). Llega a las cajas en la próxima sincronización.</summary>
    Task<UsuarioDto> EditarAsync(Guid usuarioId, EditarUsuarioDto dto, CancellationToken cancellationToken);

    Task CambiarEstadoAsync(Guid usuarioId, bool activo, CancellationToken cancellationToken);

    /// <summary>Rol nuevo con los permisos marcados. Llega a las cajas en la próxima sincronización.</summary>
    Task<RolDto> CrearRolAsync(GuardarRolDto dto, CancellationToken cancellationToken);

    /// <summary>Nombre (no en los del sistema), descripción y permisos.</summary>
    Task<RolDto> EditarRolAsync(Guid rolId, GuardarRolDto dto, CancellationToken cancellationToken);

    /// <summary>Solo un rol creado (no del sistema) que ningún usuario tenga.</summary>
    Task EliminarRolAsync(Guid rolId, CancellationToken cancellationToken);
}

/// <summary>
/// Autoservicio del usuario con la sesión abierta en el panel: consulta y edita sus propios datos (nombre completo)
/// y cambia su contraseña (pidiendo la actual). Nunca cambia su usuario (login) ni su rol.
/// </summary>
public interface IMiCuentaService
{
    Task<MiCuentaDto> ObtenerAsync(CancellationToken cancellationToken);

    /// <summary>Cambia el nombre completo del usuario actual.</summary>
    Task<MiCuentaDto> CambiarDatosAsync(CambiarMisDatosDto dto, CancellationToken cancellationToken);

    /// <summary>Cambia la contraseña del usuario actual tras verificar la actual.</summary>
    Task CambiarContrasenaAsync(CambiarMiContrasenaDto dto, CancellationToken cancellationToken);
}

public interface ITerminalService
{
    Task<IReadOnlyList<TerminalDto>> ListarAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<SucursalDto>> ListarSucursalesAsync(CancellationToken cancellationToken);

    /// <summary>Números de caja que se pueden elegir al registrar en esa sucursal (dados de baja/huecos para reusar + el siguiente nuevo); el menor primero.</summary>
    Task<IReadOnlyList<NumeroCajaDisponibleDto>> ListarNumerosDisponiblesAsync(Guid sucursalId, CancellationToken cancellationToken);

    Task<CodigoRegistroDto> GenerarCodigoRegistroAsync(Guid sucursalId, int numeroEnSucursal, CancellationToken cancellationToken);
    Task<TerminalRegistradaDto> RegistrarAsync(RegistrarTerminalDto dto, CancellationToken cancellationToken);
    Task<TerminalAutenticadaDto?> AutenticarAsync(Guid terminalId, string secreto, string versionApp, CancellationToken cancellationToken);
    Task<ConfiguracionTerminalDto> ObtenerConfiguracionAsync(Guid terminalId, CancellationToken cancellationToken);
    Task DarDeBajaAsync(Guid terminalId, CancellationToken cancellationToken);

    /// <summary>Reactiva una caja dada de baja por error (misma caja, mismo número y secreto); consume un puesto de licencia y descongela sus secuencias.</summary>
    Task ReactivarAsync(Guid terminalId, CancellationToken cancellationToken);

    /// <summary>Elimina una caja dada de baja que nunca operó (libera su número en la sucursal). Falla si tiene historial.</summary>
    Task EliminarAsync(Guid terminalId, CancellationToken cancellationToken);

    Task CambiarModoPosAsync(Guid terminalId, ModoPos modo, CancellationToken cancellationToken);
}

public interface ILicenciaService
{
    Task<LicenciaDto> ObtenerAsync(CancellationToken cancellationToken);
    Task<LicenciaDto> CargarAsync(string contenido, CancellationToken cancellationToken);
}
