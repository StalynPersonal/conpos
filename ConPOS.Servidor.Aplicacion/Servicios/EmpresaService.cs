using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class EmpresaService(
    IEmpresaRepository empresas,
    ISucursalRepository sucursales,
    IAlmacenRepository almacenes,
    ITerminalRepository terminales,
    IProveedorLicencia licencias,
    IUnidadDeTrabajo unidadDeTrabajo) : IEmpresaService
{
    public async Task<DatosEmpresaDto> ObtenerAsync(CancellationToken cancellationToken) =>
        Mapear(await EmpresaAsync(cancellationToken));

    public async Task<DatosEmpresaDto> ActualizarAsync(EmpresaDto datos, CancellationToken cancellationToken)
    {
        var empresa = await EmpresaAsync(cancellationToken);

        // El RNC es el de la licencia: cambiarlo dejaría la licencia sin validez (no se podrían registrar cajas).
        if (licencias.ObtenerActual() is { } licencia && !licencia.EsDelRnc(datos.Rnc))
        {
            throw new DominioException($"El RNC debe ser el de la licencia ({licencia.Rnc}). Para cambiarlo, pida al proveedor una licencia con el RNC nuevo.");
        }

        empresa.Actualizar(datos.Nombre, datos.Rnc, datos.NombreComercial, datos.Direccion, datos.Telefono, datos.Correo);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(empresa);
    }

    public async Task<DatosEmpresaDto> ActualizarParametrosAsync(ParametrosCajasDto parametros, CancellationToken cancellationToken)
    {
        var empresa = await EmpresaAsync(cancellationToken);
        empresa.ActualizarParametrosCaja(parametros.ToleranciaCierre, parametros.PermitirExistenciaNegativa, parametros.PrecioIncluyeItbis, parametros.MostrarEsperadoCierre);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(empresa);
    }

    public async Task<Comun.Dominio.Clientes.ProgramaPuntos> ObtenerProgramaPuntosAsync(CancellationToken cancellationToken) =>
        (await EmpresaAsync(cancellationToken)).ProgramaPuntos;

    public async Task<Comun.Dominio.Clientes.ProgramaPuntos> GuardarProgramaPuntosAsync(
        Comun.Dominio.Clientes.ProgramaPuntos programa, CancellationToken cancellationToken)
    {
        var empresa = await EmpresaAsync(cancellationToken);
        empresa.ConfigurarPuntos(programa);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return empresa.ProgramaPuntos;
    }

    public async Task<IReadOnlyList<SucursalDetalleDto>> ListarSucursalesAsync(CancellationToken cancellationToken)
    {
        var cajas = await CajasPorSucursalAsync(cancellationToken);
        return (await sucursales.ListarAsync(cancellationToken))
            .Select(s => new SucursalDetalleDto(s.Id, s.Codigo, s.Nombre, s.Direccion, s.Telefono, s.Correo, s.Activa, cajas.GetValueOrDefault(s.Id)))
            .ToList();
    }

    public async Task<SucursalDetalleDto> CrearSucursalAsync(string codigo, string nombre, string? direccion, string? telefono, string? correo, CancellationToken cancellationToken)
    {
        var nombreLimpio = await NombreLibreAsync(nombre, null, cancellationToken);
        await ValidarCodigoLibreAsync(codigo, null, cancellationToken);
        var sucursal = new Sucursal(codigo, nombreLimpio, direccion, telefono, correo);
        sucursales.Agregar(sucursal);
        almacenes.Agregar(new Almacen(sucursal.Id, "Principal", esPrincipal: true));
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new SucursalDetalleDto(sucursal.Id, sucursal.Codigo, sucursal.Nombre, sucursal.Direccion, sucursal.Telefono, sucursal.Correo, sucursal.Activa, 0);
    }

    public async Task<SucursalDetalleDto> ActualizarSucursalAsync(Guid id, string codigo, string nombre, string? direccion, string? telefono, string? correo, CancellationToken cancellationToken)
    {
        var sucursal = await sucursales.ObtenerPorIdAsync(id, cancellationToken) ?? throw new DominioException("La sucursal no existe.");
        await ValidarCodigoLibreAsync(codigo, id, cancellationToken);
        sucursal.Actualizar(codigo, await NombreLibreAsync(nombre, id, cancellationToken), direccion, telefono, correo);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new SucursalDetalleDto(sucursal.Id, sucursal.Codigo, sucursal.Nombre, sucursal.Direccion, sucursal.Telefono, sucursal.Correo, sucursal.Activa,
            (await CajasPorSucursalAsync(cancellationToken)).GetValueOrDefault(id));
    }

    private async Task<string> NombreLibreAsync(string nombre, Guid? excepto, CancellationToken cancellationToken)
    {
        var limpio = (nombre ?? string.Empty).Trim();
        if ((await sucursales.ListarAsync(cancellationToken)).Any(s => s.Id != excepto && string.Equals(s.Nombre, limpio, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DominioException($"Ya existe la sucursal \"{limpio}\".");
        }

        return limpio;
    }

    private async Task ValidarCodigoLibreAsync(string codigo, Guid? excepto, CancellationToken cancellationToken)
    {
        var normalizado = Sucursal.NormalizarCodigo(codigo);
        if ((await sucursales.ListarAsync(cancellationToken)).Any(s => s.Id != excepto && s.Codigo == normalizado))
        {
            throw new DominioException($"Ya hay una sucursal con el código {normalizado}.");
        }
    }

    private async Task<Dictionary<Guid, int>> CajasPorSucursalAsync(CancellationToken cancellationToken) =>
        (await terminales.ListarAsync(cancellationToken)).Where(t => t.EstaActiva).GroupBy(t => t.SucursalId).ToDictionary(g => g.Key, g => g.Count());

    private async Task<Empresa> EmpresaAsync(CancellationToken cancellationToken) =>
        await empresas.ObtenerAsync(cancellationToken) ?? throw new DominioException("El servidor no tiene la empresa configurada.");

    private static DatosEmpresaDto Mapear(Empresa e) => new(
        e.Nombre, e.Rnc, e.NombreComercial, e.Direccion, e.Telefono, e.Correo, e.ToleranciaCierre, e.PermitirExistenciaNegativa, e.PrecioIncluyeItbis,
        e.MostrarEsperadoCierre);
}
