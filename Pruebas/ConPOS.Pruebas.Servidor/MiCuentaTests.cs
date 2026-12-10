using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Aplicacion.Servicios;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Autoservicio "Mi cuenta": el usuario cambia sus datos y su contraseña (pidiendo la actual), nunca su usuario.</summary>
public sealed class MiCuentaTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>Construye el servicio con el usuario actual fijado (en las pruebas no hay HttpContext ni circuito Blazor).</summary>
    private async Task EnNombreDeAsync(string usuario, Func<IMiCuentaService, IServiceProvider, Task> accion)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var servicio = ActivatorUtilities.CreateInstance<MiCuentaService>(alcance.ServiceProvider, new UsuarioActualFijo(usuario));
        await accion(servicio, alcance.ServiceProvider);
    }

    [Fact]
    public async Task Cambiar_mis_datos_actualiza_el_nombre_completo_pero_no_el_usuario()
    {
        await EnNombreDeAsync(ServidorPruebas.AdminUsuario, async (servicio, _) =>
        {
            var antes = await servicio.ObtenerAsync(CancellationToken.None);
            Assert.Equal(ServidorPruebas.AdminUsuario, antes.NombreUsuario);

            var despues = await servicio.CambiarDatosAsync(new CambiarMisDatosDto("Nombre Nuevo"), CancellationToken.None);

            Assert.Equal("Nombre Nuevo", despues.NombreCompleto);
            Assert.Equal(ServidorPruebas.AdminUsuario, despues.NombreUsuario);   // el usuario no cambia
        });
    }

    [Fact]
    public async Task Cambiar_la_contrasena_con_la_actual_incorrecta_falla()
    {
        await EnNombreDeAsync(ServidorPruebas.AdminUsuario, async (servicio, _) =>
        {
            var ex = await Assert.ThrowsAsync<DominioException>(() =>
                servicio.CambiarContrasenaAsync(new CambiarMiContrasenaDto("noEsLaActual", "ClaveNueva123"), CancellationToken.None));
            Assert.Contains("actual no es correcta", ex.Message);
        });
    }

    [Fact]
    public async Task Cambiar_la_contrasena_con_la_actual_correcta_funciona_y_la_nueva_autentica()
    {
        const string nueva = "ClaveNueva2026";
        await EnNombreDeAsync(ServidorPruebas.AdminUsuario, async (servicio, sp) =>
        {
            await servicio.CambiarContrasenaAsync(
                new CambiarMiContrasenaDto(ServidorPruebas.AdminContrasena, nueva), CancellationToken.None);

            var auth = sp.GetRequiredService<IAutenticacionService>();
            Assert.Null(await auth.AutenticarAsync(ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None));
            Assert.NotNull(await auth.AutenticarAsync(ServidorPruebas.AdminUsuario, nueva, CancellationToken.None));

            // Se deja la contraseña original para no afectar a otras pruebas de la clase.
            await servicio.CambiarContrasenaAsync(
                new CambiarMiContrasenaDto(nueva, ServidorPruebas.AdminContrasena), CancellationToken.None);
        });
    }
}

/// <summary>IUsuarioActual fijo para las pruebas (sin HttpContext).</summary>
internal sealed class UsuarioActualFijo(string usuario) : IUsuarioActual
{
    public Task<UsuarioActualInfo> ObtenerAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new UsuarioActualInfo(usuario, null));
}
