using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Servicios;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConPOS.Pruebas.Integracion;

/// <summary>La caja real (SQLite + cliente HTTP) contra el servidor real (PostgreSQL), de punta a punta.</summary>
public sealed class CajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task La_caja_se_registra_obtiene_token_y_luego_entra_sin_conexion()
    {
        var urlServidor = servidor.Server.BaseAddress;
        await using var caja = await CrearCajaConectadaAsync();

        // 1. El administrador genera un código en el servidor.
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First();
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal.Id, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal.Id, numero, CancellationToken.None)).Codigo;
        });

        // 2. La caja se registra y descarga empresa, roles y usuarios.
        var registro = await caja.Obtener<IRegistroCajaService>().RegistrarAsync(urlServidor.ToString(), codigo, CancellationToken.None);
        Assert.True(registro.Exitoso, registro.Error);

        var configuracion = await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None);
        Assert.Equal("Ferretería Pruebas", configuracion!.EmpresaNombre);

        // 3. Con el secreto guardado (cifrado) obtiene un token del servidor.
        var secreto = await caja.Obtener<IAlmacenLocal>().ObtenerSecretoAsync(CancellationToken.None);
        var token = await caja.Obtener<IClienteServidor>().ObtenerTokenAsync(
            new TokenTerminalRequest(configuracion.TerminalId, secreto!, "0.1.0"), CancellationToken.None);
        Assert.True(token.Exitoso, token.Error);

        // 4. El monitor de la caja ve el servidor en línea.
        var estado = await caja.Obtener<IMonitorConexion>().VerificarAsync(CancellationToken.None);
        Assert.True(estado.ServidorDisponible);

        // 5. El administrador inicia sesión en la caja con la copia local (no consulta al servidor).
        var inicio = await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(
            ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None);
        Assert.True(inicio.Exitoso, inicio.Error);
        Assert.Equal("Administrador de Pruebas", caja.Obtener<ISesionCaja>().Actual!.NombreCompleto);

        // 6. En el servidor aparece la caja registrada.
        var terminales = await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None));
        Assert.Contains(terminales, t => t.Id == configuracion.TerminalId);
    }

    [Fact]
    public async Task Un_codigo_invalido_muestra_el_mensaje_del_servidor()
    {
        await using var caja = await CrearCajaConectadaAsync();

        var registro = await caja.Obtener<IRegistroCajaService>().RegistrarAsync(
            servidor.Server.BaseAddress.ToString(), "ZZZZ-9999", CancellationToken.None);

        Assert.False(registro.Exitoso);
        Assert.Equal("El código de registro no existe.", registro.Error);
    }

    [Fact]
    public async Task Si_el_servidor_no_existe_la_caja_lo_reporta_sin_fallar()
    {
        await using var caja = await CajaPruebas.CrearAsync(urlServidor: "http://127.0.0.1:1");

        var estado = await caja.Obtener<IMonitorConexion>().VerificarAsync(CancellationToken.None);
        var registro = await caja.Obtener<IRegistroCajaService>().RegistrarAsync("http://127.0.0.1:1", "ABCD-2345", CancellationToken.None);

        Assert.False(estado.ServidorDisponible);
        Assert.False(registro.Exitoso);
        Assert.Contains("No se pudo conectar", registro.Error);
    }

    /// <summary>Caja cuyo cliente HTTP habla con el servidor en memoria.</summary>
    private Task<CajaPruebas> CrearCajaConectadaAsync() =>
        CajaPruebas.CrearAsync(
            s => s.AddSingleton<IClienteServidor>(p => new ClienteServidorHttp(
                servidor.CreateClient(), p.GetRequiredService<IUbicacionServidor>(), NullLogger<ClienteServidorHttp>.Instance)),
            urlServidor: servidor.Server.BaseAddress.ToString());
}
