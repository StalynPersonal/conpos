using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>
/// Datos de la empresa, sucursales y parámetros de las cajas. Las cajas registradas reciben los cambios en su próxima
/// sincronización (configuración de la terminal).
/// </summary>
public interface IEmpresaService
{
    Task<DatosEmpresaDto> ObtenerAsync(CancellationToken cancellationToken);
    Task<DatosEmpresaDto> ActualizarAsync(EmpresaDto datos, CancellationToken cancellationToken);
    Task<DatosEmpresaDto> ActualizarParametrosAsync(ParametrosCajasDto parametros, CancellationToken cancellationToken);

    /// <summary>Programa de puntos de fidelidad (llega a las cajas con los parámetros).</summary>
    Task<Comun.Dominio.Clientes.ProgramaPuntos> ObtenerProgramaPuntosAsync(CancellationToken cancellationToken);
    Task<Comun.Dominio.Clientes.ProgramaPuntos> GuardarProgramaPuntosAsync(Comun.Dominio.Clientes.ProgramaPuntos programa, CancellationToken cancellationToken);

    Task<IReadOnlyList<SucursalDetalleDto>> ListarSucursalesAsync(CancellationToken cancellationToken);

    /// <summary>Crea la sucursal con su almacén principal.</summary>
    Task<SucursalDetalleDto> CrearSucursalAsync(string codigo, string nombre, string? direccion, string? telefono, string? correo, CancellationToken cancellationToken);

    Task<SucursalDetalleDto> ActualizarSucursalAsync(Guid id, string codigo, string nombre, string? direccion, string? telefono, string? correo, CancellationToken cancellationToken);
}
