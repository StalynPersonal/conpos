using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class UnidadDeTrabajo(ConPOSDbContext db) : IUnidadDeTrabajo
{
    public Task GuardarCambiosAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class EmpresaRepository(ConPOSDbContext db) : IEmpresaRepository
{
    public Task<Empresa?> ObtenerAsync(CancellationToken cancellationToken) =>
        db.Empresas.OrderBy(e => e.CreadoEn).FirstOrDefaultAsync(cancellationToken);

    public void Agregar(Empresa empresa) => db.Empresas.Add(empresa);
}

internal sealed class SucursalRepository(ConPOSDbContext db) : ISucursalRepository
{
    public Task<Sucursal?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Sucursales.FirstOrDefaultAsync(s => s.Id == id && !s.Eliminado, cancellationToken);

    public async Task<IReadOnlyList<Sucursal>> ListarActivasAsync(CancellationToken cancellationToken) =>
        await db.Sucursales.Where(s => s.Activa && !s.Eliminado).OrderBy(s => s.Nombre).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Sucursal>> ListarAsync(CancellationToken cancellationToken) =>
        await db.Sucursales.Where(s => !s.Eliminado).OrderBy(s => s.Nombre).ToListAsync(cancellationToken);

    public void Agregar(Sucursal sucursal) => db.Sucursales.Add(sucursal);
}

internal sealed class AlmacenRepository(ConPOSDbContext db) : IAlmacenRepository
{
    public Task<Almacen?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Almacenes.FirstOrDefaultAsync(a => a.Id == id && !a.Eliminado, cancellationToken);

    public void Agregar(Almacen almacen) => db.Almacenes.Add(almacen);
}

internal sealed class RolRepository(ConPOSDbContext db) : IRolRepository
{
    public async Task<IReadOnlyList<Rol>> ListarAsync(CancellationToken cancellationToken) =>
        await db.Roles.Where(r => !r.Eliminado).OrderBy(r => r.Nombre).ToListAsync(cancellationToken);

    public Task<Rol?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Roles.FirstOrDefaultAsync(r => r.Id == id && !r.Eliminado, cancellationToken);

    public Task<Rol?> ObtenerPorNombreAsync(string nombre, CancellationToken cancellationToken) =>
        db.Roles.FirstOrDefaultAsync(r => r.Nombre == nombre && !r.Eliminado, cancellationToken);

    public void Agregar(Rol rol) => db.Roles.Add(rol);
}

internal sealed class UsuarioRepository(ConPOSDbContext db) : IUsuarioRepository
{
    public Task<bool> ExisteAlgunoAsync(CancellationToken cancellationToken) =>
        db.Usuarios.AnyAsync(u => !u.Eliminado, cancellationToken);

    public Task<Usuario?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Usuarios.FirstOrDefaultAsync(u => u.Id == id && !u.Eliminado, cancellationToken);

    public Task<Usuario?> ObtenerPorNombreUsuarioAsync(string nombreUsuario, CancellationToken cancellationToken) =>
        db.Usuarios.FirstOrDefaultAsync(u => u.NombreUsuario == nombreUsuario && !u.Eliminado, cancellationToken);

    public async Task<IReadOnlyList<Usuario>> ListarAsync(CancellationToken cancellationToken) =>
        await db.Usuarios.Where(u => !u.Eliminado).OrderBy(u => u.NombreCompleto).ToListAsync(cancellationToken);

    public void Agregar(Usuario usuario) => db.Usuarios.Add(usuario);
}

internal sealed class TerminalRepository(ConPOSDbContext db) : ITerminalRepository
{
    public Task<Terminal?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Terminales.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Terminal>> ListarAsync(CancellationToken cancellationToken) =>
        await db.Terminales.OrderBy(t => t.Numero).ToListAsync(cancellationToken);

    public Task<int> ContarActivasAsync(CancellationToken cancellationToken) =>
        db.Terminales.CountAsync(t => t.Estado == EstadoTerminal.Activa, cancellationToken);

    public async Task<int> SiguienteNumeroAsync(CancellationToken cancellationToken) =>
        (await db.Terminales.MaxAsync(t => (int?)t.Numero, cancellationToken) ?? 0) + 1;

    public async Task<IReadOnlyList<NumeroCajaEnSucursal>> ListarNumerosEnSucursalAsync(Guid sucursalId, CancellationToken cancellationToken) =>
        await db.Terminales
            .Where(t => t.SucursalId == sucursalId)
            .Select(t => new NumeroCajaEnSucursal(t.NumeroEnSucursal, t.Estado))
            .ToListAsync(cancellationToken);

    public async Task<bool> TieneHistorialAsync(Guid terminalId, CancellationToken cancellationToken) =>
        await db.OperacionesRecibidas.AnyAsync(o => o.TerminalId == terminalId, cancellationToken)
        || await db.Ventas.AnyAsync(v => v.TerminalId == terminalId, cancellationToken)
        || await db.AsignacionesSecuencia.AnyAsync(a => a.TerminalId == terminalId, cancellationToken);

    public void Agregar(Terminal terminal) => db.Terminales.Add(terminal);

    public void Eliminar(Terminal terminal) => db.Terminales.Remove(terminal);
}

internal sealed class CodigoRegistroRepository(ConPOSDbContext db) : ICodigoRegistroRepository
{
    public Task<CodigoRegistro?> ObtenerPorCodigoAsync(string codigo, CancellationToken cancellationToken) =>
        db.CodigosRegistro.FirstOrDefaultAsync(c => c.Codigo == codigo, cancellationToken);

    public void Agregar(CodigoRegistro codigo) => db.CodigosRegistro.Add(codigo);
}

internal sealed class AuditoriaRepository(ConPOSDbContext db) : IAuditoriaRepository
{
    public async Task<IReadOnlyList<RegistroAuditoria>> ListarRecientesAsync(int cantidad, CancellationToken cancellationToken) =>
        await db.RegistrosAuditoria.AsNoTracking().OrderByDescending(r => r.Fecha).Take(cantidad).ToListAsync(cancellationToken);
}
