using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Terminales;

namespace ConPOS.Comun.Dominio.Repositorios;

public interface IUnidadDeTrabajo
{
    Task GuardarCambiosAsync(CancellationToken cancellationToken);
}

public interface IEmpresaRepository
{
    Task<Empresa?> ObtenerAsync(CancellationToken cancellationToken);
    void Agregar(Empresa empresa);
}

public interface ISucursalRepository
{
    Task<Sucursal?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Sucursal>> ListarActivasAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<Sucursal>> ListarAsync(CancellationToken cancellationToken);
    void Agregar(Sucursal sucursal);
}

public interface IAlmacenRepository
{
    Task<Almacen?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(Almacen almacen);
}

public interface IRolRepository
{
    Task<IReadOnlyList<Rol>> ListarAsync(CancellationToken cancellationToken);
    Task<Rol?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Rol?> ObtenerPorNombreAsync(string nombre, CancellationToken cancellationToken);
    void Agregar(Rol rol);
}

public interface IUsuarioRepository
{
    Task<bool> ExisteAlgunoAsync(CancellationToken cancellationToken);
    Task<Usuario?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Usuario?> ObtenerPorNombreUsuarioAsync(string nombreUsuario, CancellationToken cancellationToken);
    Task<IReadOnlyList<Usuario>> ListarAsync(CancellationToken cancellationToken);
    void Agregar(Usuario usuario);
}

public interface ITerminalRepository
{
    Task<Terminal?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Terminal>> ListarAsync(CancellationToken cancellationToken);
    Task<int> ContarActivasAsync(CancellationToken cancellationToken);
    Task<int> SiguienteNumeroAsync(CancellationToken cancellationToken);

    /// <summary>Siguiente número de caja dentro de la sucursal (cada sucursal numera sus cajas desde 1).</summary>
    Task<int> SiguienteNumeroEnSucursalAsync(Guid sucursalId, CancellationToken cancellationToken);
    void Agregar(Terminal terminal);
}

public interface ICodigoRegistroRepository
{
    Task<CodigoRegistro?> ObtenerPorCodigoAsync(string codigo, CancellationToken cancellationToken);
    void Agregar(CodigoRegistro codigo);
}

public interface IAuditoriaRepository
{
    Task<IReadOnlyList<RegistroAuditoria>> ListarRecientesAsync(int cantidad, CancellationToken cancellationToken);
}
