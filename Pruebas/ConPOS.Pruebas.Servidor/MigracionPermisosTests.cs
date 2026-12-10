using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>La migración a permisos granulares (ADR 0020) reparte los permisos heredados al arrancar.</summary>
public sealed class MigracionPermisosTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private const string Nombre = "Compras heredado";

    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Un_rol_con_permiso_heredado_recibe_los_granulares_y_la_migracion_es_idempotente()
    {
        // Rol como el de una instalación anterior: solo el permiso heredado.
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            db.Roles.Add(new Rol(Nombre, null, [Permisos.AdminCompras]));
            await db.SaveChangesAsync();
        }

        await servidor.EjecutarAsync<IDatosBaseService>(s => s.AsegurarAsync(CancellationToken.None));

        async Task<Rol> LeerAsync()
        {
            await using var alcance = servidor.Services.CreateAsyncScope();
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            return await db.Roles.AsNoTracking().SingleAsync(r => r.Nombre == Nombre);
        }

        var migrado = await LeerAsync();
        Assert.Contains(Permisos.AdminCompras, migrado.Permisos);   // se conserva durante la transición
        Assert.Contains(Permisos.ComprasOrdenesVer, migrado.Permisos);
        Assert.Contains(Permisos.ComprasOrdenesGestionar, migrado.Permisos);
        Assert.Contains(Permisos.ComprasRecepcionesGestionar, migrado.Permisos);
        Assert.Contains(Permisos.ComprasVencimientosVer, migrado.Permisos);

        // Segunda pasada: no cambia nada.
        await servidor.EjecutarAsync<IDatosBaseService>(s => s.AsegurarAsync(CancellationToken.None));
        var otraVez = await LeerAsync();
        Assert.Equal(migrado.Permisos.OrderBy(p => p), otraVez.Permisos.OrderBy(p => p));
    }
}
