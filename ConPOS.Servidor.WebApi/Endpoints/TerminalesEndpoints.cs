using System.Security.Claims;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConPOS.Servidor.WebApi.Endpoints;

public sealed class TerminalesEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(RutasApi.Terminales).WithTags("Terminales");

        grupo.MapPost("/registrar", Registrar)
            .AllowAnonymous()
            .WithSummary("Registra una caja nueva con un código de un solo uso (consume un puesto de licencia)");

        grupo.MapPost("/token", ObtenerToken)
            .AllowAnonymous()
            .WithSummary("La caja se autentica con su secreto y recibe un token");

        grupo.MapGet("/configuracion", ObtenerConfiguracion)
            .RequireAuthorization(ReclamosConPOS.PoliticaTerminal)
            .WithSummary("Empresa, sucursal, roles y usuarios para trabajar sin conexión");
    }

    private static async Task<Ok<RegistrarTerminalResponse>> Registrar(
        RegistrarTerminalRequest request, ITerminalService servicio, CancellationToken cancellationToken)
    {
        var registrada = await servicio.RegistrarAsync(
            new RegistrarTerminalDto(request.TerminalId, request.CodigoRegistro, request.NombreEquipo, request.VersionApp),
            cancellationToken);

        return TypedResults.Ok(new RegistrarTerminalResponse(
            registrada.TerminalId, registrada.Numero, registrada.Secreto, Mapear(registrada.Configuracion)));
    }

    private static async Task<Results<Ok<TokenTerminalResponse>, UnauthorizedHttpResult>> ObtenerToken(
        TokenTerminalRequest request, ITerminalService servicio, GeneradorTokenTerminal generador, CancellationToken cancellationToken)
    {
        var terminal = await servicio.AutenticarAsync(request.TerminalId, request.Secreto, request.VersionApp, cancellationToken);
        if (terminal is null)
        {
            return TypedResults.Unauthorized();
        }

        var (token, expira) = generador.Generar(terminal);
        return TypedResults.Ok(new TokenTerminalResponse(token, expira));
    }

    private static async Task<Ok<ConfiguracionTerminalResponse>> ObtenerConfiguracion(
        ClaimsPrincipal usuario, ITerminalService servicio, CancellationToken cancellationToken)
    {
        var terminalId = Guid.Parse(usuario.FindFirstValue(ReclamosConPOS.Terminal)!);
        var configuracion = await servicio.ObtenerConfiguracionAsync(terminalId, cancellationToken);
        return TypedResults.Ok(Mapear(configuracion));
    }

    private static ConfiguracionTerminalResponse Mapear(ConfiguracionTerminalDto c) => new(
        new EmpresaResponse(c.Empresa.Nombre, c.Empresa.Rnc, c.Empresa.NombreComercial, c.Empresa.Direccion, c.Empresa.Telefono, c.Empresa.Correo),
        new SucursalResponse(c.Sucursal.Id, c.Sucursal.Nombre, c.Sucursal.Direccion, c.Sucursal.Telefono, c.Sucursal.Correo),
        c.NumeroCaja,
        c.CodigoCaja,
        c.AlmacenId,
        c.Roles.Select(r => new RolCajaResponse(r.Id, r.Nombre, r.Permisos, r.ChangeVersion, r.Eliminado)).ToList(),
        c.Usuarios.Select(u => new UsuarioCajaResponse(u.Id, u.NombreUsuario, u.NombreCompleto, u.HashContrasena,
            u.HashPin, u.RolId, u.Activo, u.ChangeVersion, u.Eliminado, u.DescuentoMaximo)).ToList(),
        c.Parametros is { } p
            ? new ParametrosCajaResponse(p.ToleranciaCierre, p.PermitirExistenciaNegativa, p.PrecioIncluyeItbis, p.MostrarEsperadoCierre,
                p.Puntos is { } pp ? new ProgramaPuntosResponse(pp.Activo, pp.MontoPorPunto, pp.PuntosPorMonto, pp.ValorPunto, pp.MinimoCanje, pp.MesesVencimiento) : null)
            : null,
        (int)c.ModoPos);
}
