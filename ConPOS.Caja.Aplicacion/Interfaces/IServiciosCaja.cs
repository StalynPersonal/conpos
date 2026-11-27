using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Comun.Contratos.Terminales;

namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Base de datos local de la caja (SQLite).</summary>
public interface IAlmacenLocal
{
    Task<ConfiguracionCajaDto?> ObtenerConfiguracionAsync(CancellationToken cancellationToken);

    /// <summary>Guarda en una transacción la configuración, el secreto protegido, los roles y los usuarios.</summary>
    Task GuardarRegistroAsync(Guid terminalId, Uri servidor, RegistrarTerminalResponse respuesta, CancellationToken cancellationToken);

    /// <summary>
    /// Datos de la empresa, la sucursal y el almacén, y los parámetros que fija el servidor. Se aplican en cada
    /// sincronización: así los cambios hechos en el panel llegan a las cajas ya registradas.
    /// </summary>
    Task ActualizarConfiguracionAsync(ConfiguracionTerminalResponse configuracion, CancellationToken cancellationToken);

    Task<string?> ObtenerSecretoAsync(CancellationToken cancellationToken);

    Task<UsuarioLocalDto?> ObtenerUsuarioAsync(string nombreUsuario, CancellationToken cancellationToken);

    /// <summary>Usuarios activos con PIN y permiso de autorizar.</summary>
    Task<IReadOnlyList<SupervisorLocalDto>> ObtenerSupervisoresAsync(CancellationToken cancellationToken);

    Task RegistrarAuditoriaAsync(string operacion, string entidad, Guid? entidadId, string? detalle, string? usuario, CancellationToken cancellationToken);
}

/// <summary>Usuario con sesión abierta en esta caja (una sola a la vez).</summary>
public interface ISesionCaja
{
    SesionUsuario? Actual { get; }
    bool HaySesion { get; }
    event Action? Cambio;
    void Iniciar(SesionUsuario sesion);
    void Cerrar();
    bool TienePermiso(string permiso);
}

public interface IRegistroCajaService
{
    Task<bool> EstaRegistradaAsync(CancellationToken cancellationToken);
    Task<ResultadoOperacion> RegistrarAsync(string urlServidor, string codigoRegistro, CancellationToken cancellationToken);
}

public interface IAutenticacionLocalService
{
    Task<ResultadoOperacion> IniciarSesionAsync(string nombreUsuario, string contrasena, CancellationToken cancellationToken);
    Task CerrarSesionAsync(CancellationToken cancellationToken);
}
