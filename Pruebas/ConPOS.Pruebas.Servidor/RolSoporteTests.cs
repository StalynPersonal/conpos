using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>El rol Soporte (configuración y reportes de la caja) también llega a las instalaciones que ya existían.</summary>
public sealed class RolSoporteTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<IReadOnlyList<RolDto>> RolesAsync() =>
        servidor.EjecutarAsync<IUsuarioService, IReadOnlyList<RolDto>>(s => s.ListarRolesAsync(CancellationToken.None));

    [Fact]
    public async Task Una_instalacion_sin_el_rol_Soporte_lo_recibe_al_arrancar()
    {
        // Instalación nueva: viene con la configuración inicial.
        var soporte = Assert.Single(await RolesAsync(), r => r.Nombre == Rol.Soporte);
        Assert.Equal([Permisos.SoporteCaja], soporte.Permisos);
        // caja.soporte no es exclusivo de Soporte: el Administrador también lo tiene (tiene todos los permisos).
        Assert.Contains(await RolesAsync(), r => r.Nombre == Rol.Administrador && r.Permisos.Contains(Permisos.SoporteCaja));

        // Instalación anterior (sin el rol): se quita y el arranque lo vuelve a crear, una sola vez.
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            await db.Roles.Where(r => r.Nombre == Rol.Soporte).ExecuteDeleteAsync();
        }

        Assert.DoesNotContain(await RolesAsync(), r => r.Nombre == Rol.Soporte);
        await servidor.EjecutarAsync<IDatosBaseService>(s => s.AsegurarAsync(CancellationToken.None));
        await servidor.EjecutarAsync<IDatosBaseService>(s => s.AsegurarAsync(CancellationToken.None));
        Assert.Single(await RolesAsync(), r => r.Nombre == Rol.Soporte);
    }
}
