using System.Net;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ConPOS.Pruebas.Servidor;

public sealed class ConfiguracionInicialYAccesoTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>
{
    [Fact]
    public async Task Flujo_completo_asistente_login_y_panel()
    {
        var cliente = servidor.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        // 1. Sin configurar, el panel lleva al asistente.
        var sinConfigurar = await cliente.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, sinConfigurar.StatusCode);
        Assert.Equal("/configuracion-inicial", sinConfigurar.Headers.Location?.OriginalString);

        // 2. Configuración inicial (empresa, sucursal, roles, administrador).
        await servidor.ConfigurarAsync();
        await Assert.ThrowsAsync<DominioException>(servidor.ConfigurarAsync);

        // 3. Configurado pero sin sesión: el panel pide iniciar sesión.
        var sinSesion = await cliente.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, sinSesion.StatusCode);
        Assert.StartsWith("http://localhost/cuenta/entrar", sinSesion.Headers.Location?.ToString());

        // 4. Contraseña incorrecta.
        var fallido = await Entrar(cliente, ServidorPruebas.AdminUsuario, "incorrecta");
        Assert.Contains("error=1", fallido.Headers.Location?.OriginalString);

        // 5. Contraseña correcta: cookie de sesión y acceso al panel.
        var correcto = await Entrar(cliente, ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena);
        Assert.Equal("/admin", correcto.Headers.Location?.OriginalString);

        var panel = await cliente.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, panel.StatusCode);
        Assert.Contains("Dashboard", await panel.Content.ReadAsStringAsync());

        var usuarios = await cliente.GetAsync("/admin/usuarios");
        Assert.Equal(HttpStatusCode.OK, usuarios.StatusCode);

        // 6. Cerrar sesión.
        await cliente.GetAsync("/cuenta/salir");
        var despuesDeSalir = await cliente.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, despuesDeSalir.StatusCode);
    }

    [Fact]
    public async Task El_login_no_redirige_fuera_del_servidor()
    {
        await servidor.ConfigurarSiFaltaAsync();
        var cliente = servidor.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var respuesta = await Entrar(cliente, ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, "https://sitio-malicioso.com");

        Assert.Equal("/admin", respuesta.Headers.Location?.OriginalString);
    }

    private static Task<HttpResponseMessage> Entrar(HttpClient cliente, string usuario, string contrasena, string returnUrl = "/admin") =>
        cliente.PostAsync("/cuenta/entrar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["usuario"] = usuario,
            ["contrasena"] = contrasena,
            ["returnUrl"] = returnUrl,
        }));
}
