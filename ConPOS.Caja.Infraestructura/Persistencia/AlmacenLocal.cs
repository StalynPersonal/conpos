using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Caja.Infraestructura.Seguridad;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Seguridad;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class AlmacenLocal(
    IDbContextFactory<CajaDbContext> fabrica,
    IProtectorDatos protector,
    TimeProvider reloj) : IAlmacenLocal
{
    public async Task<ConfiguracionCajaDto?> ObtenerConfiguracionAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var c = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return c is null
            ? null
            : new ConfiguracionCajaDto(c.TerminalId, c.NumeroCaja, c.EmpresaNombre, c.EmpresaRnc, c.SucursalId, c.SucursalNombre, c.UrlServidor, c.RegistradaEn, c.AlmacenId,
                c.EmpresaDireccion, c.EmpresaTelefono, c.EmpresaCorreo, c.SucursalDireccion, c.SucursalTelefono, c.SucursalCorreo, c.RestauradaEn, c.CodigoCaja, c.ModoPos);
    }

    public async Task GuardarRegistroAsync(Guid terminalId, Uri servidor, RegistrarTerminalResponse respuesta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var configuracion = respuesta.Configuracion;
        db.Configuracion.Add(new ConfiguracionLocal
        {
            TerminalId = terminalId,
            // El número que ve el usuario y que encabeza los documentos es el de la caja DENTRO de su sucursal
            // (cada sucursal tiene su Caja 1), no el número global interno de respuesta.Numero.
            NumeroCaja = configuracion.NumeroCaja,
            CodigoCaja = configuracion.CodigoCaja,
            EmpresaNombre = configuracion.Empresa.NombreComercial ?? configuracion.Empresa.Nombre,
            EmpresaRnc = configuracion.Empresa.Rnc,
            SucursalId = configuracion.Sucursal.Id,
            SucursalNombre = configuracion.Sucursal.Nombre,
            EmpresaDireccion = configuracion.Empresa.Direccion,
            EmpresaTelefono = configuracion.Empresa.Telefono,
            EmpresaCorreo = configuracion.Empresa.Correo,
            SucursalDireccion = configuracion.Sucursal.Direccion,
            SucursalTelefono = configuracion.Sucursal.Telefono,
            SucursalCorreo = configuracion.Sucursal.Correo,
            AlmacenId = configuracion.AlmacenId,
            ModoPos = (ConPOS.Comun.Dominio.Terminales.ModoPos)configuracion.ModoPos,
            UrlServidor = servidor.ToString(),
            SecretoProtegido = protector.Proteger(respuesta.Secreto),
            RegistradaEn = reloj.GetUtcNow(),
        });

        // Al registrarse la caja aún no tiene datos: se reemplaza cualquier resto de un intento anterior.
        await db.Usuarios.ExecuteDeleteAsync(cancellationToken);
        await db.Roles.ExecuteDeleteAsync(cancellationToken);
        db.Roles.AddRange(configuracion.Roles.Select(r => Rol.Replicar(r.Id, r.Nombre, r.Permisos, r.ChangeVersion, r.Eliminado)));
        db.Usuarios.AddRange(configuracion.Usuarios.Select(u => Usuario.Replicar(
            u.Id, u.NombreUsuario, u.NombreCompleto, u.HashContrasena, u.HashPin, u.RolId, u.Activo, u.ChangeVersion, u.Eliminado, u.DescuentoMaximo)));
        if (configuracion.Parametros is { } parametros)
        {
            await ParametrosLocalesSqlite.AplicarDelServidorAsync(
                db, parametros.ToleranciaCierre, parametros.PermitirExistenciaNegativa,
                parametros.PrecioIncluyeItbis, parametros.MostrarEsperadoCierre, Programa(parametros.Puntos), reloj.GetUtcNow(), cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
    }

    public async Task ActualizarConfiguracionAsync(ConfiguracionTerminalResponse configuracion, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var c = await db.Configuracion.FirstOrDefaultAsync(x => x.Id == ConfiguracionLocal.IdUnico, cancellationToken);
        if (c is null)
        {
            return;
        }

        c.EmpresaNombre = configuracion.Empresa.NombreComercial ?? configuracion.Empresa.Nombre;
        c.EmpresaRnc = configuracion.Empresa.Rnc;
        c.EmpresaDireccion = configuracion.Empresa.Direccion;
        c.EmpresaTelefono = configuracion.Empresa.Telefono;
        c.EmpresaCorreo = configuracion.Empresa.Correo;
        c.SucursalId = configuracion.Sucursal.Id;
        c.SucursalNombre = configuracion.Sucursal.Nombre;
        c.SucursalDireccion = configuracion.Sucursal.Direccion;
        c.SucursalTelefono = configuracion.Sucursal.Telefono;
        c.SucursalCorreo = configuracion.Sucursal.Correo;
        c.NumeroCaja = configuracion.NumeroCaja;
        c.CodigoCaja = configuracion.CodigoCaja;
        c.AlmacenId = configuracion.AlmacenId;
        c.ModoPos = (ConPOS.Comun.Dominio.Terminales.ModoPos)configuracion.ModoPos;
        if (configuracion.Parametros is { } parametros)
        {
            await ParametrosLocalesSqlite.AplicarDelServidorAsync(
                db, parametros.ToleranciaCierre, parametros.PermitirExistenciaNegativa,
                parametros.PrecioIncluyeItbis, parametros.MostrarEsperadoCierre, Programa(parametros.Puntos), reloj.GetUtcNow(), cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static ConPOS.Comun.Dominio.Clientes.ProgramaPuntos? Programa(ProgramaPuntosResponse? p) =>
        p is null ? null : new(p.Activo, p.MontoPorPunto, p.PuntosPorMonto, p.ValorPunto, p.MinimoCanje, p.MesesVencimiento);

    public async Task<string?> ObtenerSecretoAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var protegido = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => c.SecretoProtegido).FirstOrDefaultAsync(cancellationToken);
        return protegido is { Length: > 0 } ? protector.Desproteger(protegido) : null;
    }

    public async Task<UsuarioLocalDto?> ObtenerUsuarioAsync(string nombreUsuario, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var usuario = await db.Usuarios.AsNoTracking()
            .FirstOrDefaultAsync(u => u.NombreUsuario == nombreUsuario && !u.Eliminado, cancellationToken);
        if (usuario is null)
        {
            return null;
        }

        var rol = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == usuario.RolId && !r.Eliminado, cancellationToken);
        return new UsuarioLocalDto(
            usuario.Id, usuario.NombreUsuario, usuario.NombreCompleto, usuario.HashContrasena, usuario.Activo,
            rol?.Nombre ?? string.Empty, rol?.Permisos.ToList() ?? [], usuario.DescuentoMaximo);
    }

    public async Task<IReadOnlyList<SupervisorLocalDto>> ObtenerSupervisoresAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var roles = (await db.Roles.AsNoTracking().Where(r => !r.Eliminado).ToListAsync(cancellationToken))
            .Where(r => r.TienePermiso(Permisos.Autorizar))
            .ToDictionary(r => r.Id);

        var usuarios = await db.Usuarios.AsNoTracking()
            .Where(u => u.Activo && !u.Eliminado && u.HashPin != null)
            .ToListAsync(cancellationToken);

        return usuarios
            .Where(u => roles.ContainsKey(u.RolId))
            .Select(u => new SupervisorLocalDto(u.Id, u.NombreUsuario, u.NombreCompleto, u.HashPin!, roles[u.RolId].Permisos.ToList(), u.DescuentoMaximo))
            .ToList();
    }

    public async Task RegistrarAuditoriaAsync(
        string operacion, string entidad, Guid? entidadId, string? detalle, string? usuario, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var terminalId = await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(c => (Guid?)c.TerminalId).FirstOrDefaultAsync(cancellationToken);
        db.RegistrosAuditoria.Add(new RegistroAuditoria(reloj.GetUtcNow(), usuario, terminalId, operacion, entidad, entidadId, null, detalle));
        await db.SaveChangesAsync(cancellationToken);
    }
}
