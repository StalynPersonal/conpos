using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Caja;

public sealed class RegistroYSesionTests
{
    private static readonly Guid RolCajero = Guid.CreateVersion7();
    private static readonly Guid UsuarioActivo = Guid.CreateVersion7();
    private static readonly Guid AlmacenPrincipal = Guid.CreateVersion7();
    private const string Secreto = "secreto-de-la-caja-1234567890";

    [Fact]
    public async Task Sin_registrar_no_hay_configuracion_y_la_url_invalida_se_rechaza()
    {
        await using var caja = await CajaPruebas.CrearAsync(s => CajaPruebas.Reemplazar<IClienteServidor>(s, new ServidorFalso()));
        var registro = caja.Obtener<IRegistroCajaService>();

        Assert.False(await registro.EstaRegistradaAsync(CancellationToken.None));

        var resultado = await registro.RegistrarAsync("no-es-una-url", "ABCD-2345", CancellationToken.None);
        Assert.False(resultado.Exitoso);
        Assert.Contains("dirección del servidor", resultado.Error);
    }

    [Fact]
    public async Task El_error_del_servidor_se_muestra_y_no_se_guarda_nada()
    {
        var servidor = new ServidorFalso { Error = "Licencia agotada: 3 de 3 cajas en uso." };
        await using var caja = await CajaPruebas.CrearAsync(s => CajaPruebas.Reemplazar<IClienteServidor>(s, servidor));

        var resultado = await caja.Obtener<IRegistroCajaService>().RegistrarAsync("http://192.168.1.10:5080", "ABCD-2345", CancellationToken.None);

        Assert.Equal("Licencia agotada: 3 de 3 cajas en uso.", resultado.Error);
        Assert.False(await caja.Obtener<IRegistroCajaService>().EstaRegistradaAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Registrar_guarda_configuracion_usuarios_y_secreto_cifrado()
    {
        var servidor = new ServidorFalso();
        await using var caja = await CajaPruebas.CrearAsync(s => CajaPruebas.Reemplazar<IClienteServidor>(s, servidor));

        var resultado = await caja.Obtener<IRegistroCajaService>().RegistrarAsync("http://192.168.1.10:5080", "abcd2345", CancellationToken.None);

        Assert.True(resultado.Exitoso, resultado.Error);
        Assert.Equal("abcd2345", servidor.UltimaSolicitud!.CodigoRegistro);

        var almacen = caja.Obtener<IAlmacenLocal>();
        var configuracion = await almacen.ObtenerConfiguracionAsync(CancellationToken.None);
        Assert.NotNull(configuracion);
        Assert.Equal(servidor.UltimaSolicitud.TerminalId, configuracion.TerminalId);
        Assert.Equal(1, configuracion.NumeroCaja); // el de la sucursal, no el global (3) de RegistrarTerminalResponse.Numero
        Assert.Equal(AlmacenPrincipal, configuracion.AlmacenId);
        Assert.Equal("Ferretería X", configuracion.EmpresaNombre);
        Assert.Equal(new Uri("http://192.168.1.10:5080"), caja.Obtener<IUbicacionServidor>().Url);

        // El secreto se recupera, pero en la base no está en texto plano.
        Assert.Equal(Secreto, await almacen.ObtenerSecretoAsync(CancellationToken.None));
        var db = await caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        var guardado = await db.Configuracion.Select(c => c.SecretoProtegido).SingleAsync();
        Assert.DoesNotContain(Secreto, System.Text.Encoding.UTF8.GetString(guardado));

        Assert.Equal(2, await db.Usuarios.CountAsync());
        Assert.Contains(await db.RegistrosAuditoria.ToListAsync(), r => r.Operacion == "RegistroCaja");
    }

    [Fact]
    public async Task Login_sin_conexion_con_usuarios_locales()
    {
        await using var caja = await CajaPruebas.CrearAsync(s => CajaPruebas.Reemplazar<IClienteServidor>(s, new ServidorFalso()));
        await caja.Obtener<IRegistroCajaService>().RegistrarAsync("http://192.168.1.10:5080", "ABCD-2345", CancellationToken.None);
        var autenticacion = caja.Obtener<IAutenticacionLocalService>();
        var sesion = caja.Obtener<ISesionCaja>();

        var incorrecto = await autenticacion.IniciarSesionAsync("cajero", "otra", CancellationToken.None);
        Assert.False(incorrecto.Exitoso);
        Assert.False(sesion.HaySesion);

        var desactivado = await autenticacion.IniciarSesionAsync("inactivo", "clave123", CancellationToken.None);
        Assert.Equal("El usuario está desactivado.", desactivado.Error);

        var correcto = await autenticacion.IniciarSesionAsync(" CAJERO ", "clave123", CancellationToken.None);
        Assert.True(correcto.Exitoso);
        Assert.Equal("Cajero Uno", sesion.Actual!.NombreCompleto);
        Assert.True(sesion.TienePermiso(Permisos.Vender));
        Assert.False(sesion.TienePermiso(Permisos.UsuariosVer));

        await autenticacion.CerrarSesionAsync(CancellationToken.None);
        Assert.False(sesion.HaySesion);

        var db = await caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        var operaciones = await db.RegistrosAuditoria.Select(r => r.Operacion).ToListAsync();
        Assert.Equal(2, operaciones.Count(o => o == "InicioSesionFallido"));
        Assert.Contains("InicioSesion", operaciones);
        Assert.Contains("CierreSesion", operaciones);
    }

    /// <summary>Simula el servidor: devuelve una respuesta de registro fija o un error.</summary>
    private sealed class ServidorFalso : IClienteServidor
    {
        public string? Error { get; init; }
        public RegistrarTerminalRequest? UltimaSolicitud { get; private set; }

        public Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken) =>
            Task.FromResult<EstadoServidorResponse?>(null);

        public Task<ResultadoServidor<RegistrarTerminalResponse>> RegistrarAsync(
            Uri servidor, RegistrarTerminalRequest solicitud, CancellationToken cancellationToken)
        {
            UltimaSolicitud = solicitud;
            if (Error is not null)
            {
                return Task.FromResult(new ResultadoServidor<RegistrarTerminalResponse>(null, Error));
            }

            var configuracion = new ConfiguracionTerminalResponse(
                new EmpresaResponse("Ferretería X SRL", "101000000", "Ferretería X", null, null),
                new SucursalResponse(Guid.CreateVersion7(), "Principal", null),
                // Número DENTRO de la sucursal (1), distinto del número global (3): la caja debe guardar y mostrar este.
                1,
                "0101",
                AlmacenPrincipal,
                [new RolCajaResponse(RolCajero, Rol.Cajero, [Permisos.Vender, Permisos.AbrirCerrarTurno], 5, false)],
                [
                    new UsuarioCajaResponse(UsuarioActivo, "cajero", "Cajero Uno", HasherContrasena.Hash("clave123"), null, RolCajero, true, 6, false),
                    new UsuarioCajaResponse(Guid.CreateVersion7(), "inactivo", "Ex Cajero", HasherContrasena.Hash("clave123"), null, RolCajero, false, 7, false),
                ]);

            return Task.FromResult(new ResultadoServidor<RegistrarTerminalResponse>(
                new RegistrarTerminalResponse(solicitud.TerminalId, 3, Secreto, configuracion), null));
        }

        public Task<ResultadoServidor<TokenTerminalResponse>> ObtenerTokenAsync(TokenTerminalRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<EnviarOperacionesResponse>> EnviarOperacionesAsync(string token, EnviarOperacionesRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<CambiosResponse<T>>> ObtenerCambiosAsync<T>(string token, string entidad, long desde, int limite, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<string>> EnviarLatidoAsync(string token, LatidoRequest latido, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Terminales.ConfiguracionTerminalResponse>> ObtenerConfiguracionAsync(
            string token, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<string>> EnviarCorreoAsync(string token, EnviarCorreoRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SecuenciasCajaResponse>> ObtenerSecuenciasAsync(string token, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SolicitarSecuenciaResponse>> SolicitarSecuenciaAsync(
            string token, ConPOS.Comun.Contratos.Secuencias.SolicitarSecuenciaRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EnviarComprobantesResponse>> EnviarComprobantesAsync(
            string token, ConPOS.Comun.Contratos.Fiscal.EnviarComprobantesRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EstadosFiscalesResponse>> ConsultarEstadosFiscalesAsync(
            string token, ConPOS.Comun.Contratos.Fiscal.EstadosFiscalesRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.CotizacionConsultaResponse>> ObtenerCotizacionAsync(
            string token, string numero, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.VentaDevolucionResponse>> ObtenerVentaParaDevolucionAsync(
            string token, string encf, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.NotaCreditoConsultaResponse>> ObtenerNotaCreditoAsync(
            string token, string encf, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.DevolucionConsultaResponse>> ObtenerDevolucionAsync(
            string token, string texto, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.AbonoConsultaResponse>> ObtenerAbonoAsync(
            string token, string numero, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<string>> EnviarRespaldoAsync(string token, string nombre, Stream contenido, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
