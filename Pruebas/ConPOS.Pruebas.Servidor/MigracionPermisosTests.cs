using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>La migración de limpieza (ADR 0020 Fase 5) convierte los roles con permisos heredados y los quita al arrancar.</summary>
public sealed class MigracionPermisosTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private const string Nombre = "Compras heredado";

    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Un_rol_con_permiso_heredado_se_convierte_a_granulares_lo_quita_y_es_idempotente()
    {
        // Rol como el de una instalación anterior: solo el permiso heredado. Se inyecta con Replicar porque la
        // validación normal (AsignarPermisos) ya rechaza los códigos heredados: no están en el catálogo.
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            db.Roles.Add(Rol.Replicar(Guid.CreateVersion7(), Nombre, [Permisos.AdminCompras], version: 1, eliminado: false));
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
        Assert.DoesNotContain(Permisos.AdminCompras, migrado.Permisos);   // el heredado se quita
        Assert.Contains(Permisos.ComprasOrdenesVer, migrado.Permisos);
        Assert.Contains(Permisos.ComprasOrdenesGestionar, migrado.Permisos);
        Assert.Contains(Permisos.ComprasRecepcionesGestionar, migrado.Permisos);
        Assert.Contains(Permisos.ComprasVencimientosVer, migrado.Permisos);
        Assert.All(migrado.Permisos, p => Assert.True(Permisos.Existe(p)));   // solo códigos del catálogo

        // Segunda pasada: no cambia nada.
        await servidor.EjecutarAsync<IDatosBaseService>(s => s.AsegurarAsync(CancellationToken.None));
        var otraVez = await LeerAsync();
        Assert.Equal(migrado.Permisos.OrderBy(p => p), otraVez.Permisos.OrderBy(p => p));
    }
}
