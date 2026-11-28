using System.Text.Json;
using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

public sealed class AuditoriaYSincronizacionTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Cada_alta_queda_auditada_sin_copiar_hashes()
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var admin = await db.Usuarios.SingleAsync(u => u.NombreUsuario == ServidorPruebas.AdminUsuario);

        var registros = await db.RegistrosAuditoria.AsNoTracking().ToListAsync();

        Assert.Contains(registros, r => r is { Entidad: "Empresa", Operacion: RegistroAuditoria.Crear });
        Assert.Contains(registros, r => r is { Entidad: "Sucursal", Operacion: RegistroAuditoria.Crear });
        var altaAdmin = Assert.Single(registros, r => r.EntidadId == admin.Id && r.Operacion == RegistroAuditoria.Crear);
        Assert.Equal("***", Valor(altaAdmin.ValoresNuevos, "HashContrasena"));
        Assert.DoesNotContain("pbkdf2", altaAdmin.ValoresNuevos);
        Assert.Equal("sistema", altaAdmin.Usuario);
    }

    [Fact]
    public async Task Las_entidades_sincronizables_reciben_versiones_unicas_crecientes()
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();

        var versiones = await db.Roles.Select(r => r.ChangeVersion)
            .Concat(db.Usuarios.Select(u => u.ChangeVersion))
            .Concat(db.Sucursales.Select(s => s.ChangeVersion))
            .ToListAsync();

        Assert.All(versiones, v => Assert.True(v > 0));
        Assert.Equal(versiones.Count, versiones.Distinct().Count());
    }

    [Fact]
    public async Task Modificar_un_usuario_audita_el_cambio_y_sube_su_version()
    {
        var creado = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(async s =>
        {
            var roles = await s.ListarRolesAsync(CancellationToken.None);
            return await s.CrearAsync(new CrearUsuarioDto("cajero1", "Cajero Uno", "clave123", roles.First(r => r.Nombre == "Supervisor").Id, "1234"), CancellationToken.None);
        });

        long VersionActual()
        {
            using var alcance = servidor.Services.CreateScope();
            return alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>().Usuarios.Single(u => u.Id == creado.Id).ChangeVersion;
        }

        var versionAntes = VersionActual();
        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(creado.Id, activo: false, CancellationToken.None));
        var versionDespues = VersionActual();

        Assert.True(versionDespues > versionAntes);

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var modificacion = await db.RegistrosAuditoria.AsNoTracking()
            .SingleAsync(r => r.EntidadId == creado.Id && r.Operacion == RegistroAuditoria.Modificar);
        Assert.Equal("True", Valor(modificacion.ValoresAnteriores, "Activo"));
        Assert.Equal("False", Valor(modificacion.ValoresNuevos, "Activo"));
    }

    /// <summary>PostgreSQL normaliza el jsonb (espacios, orden), así que se lee como JSON y no como texto.</summary>
    private static string? Valor(string? json, string propiedad)
    {
        Assert.NotNull(json);
        var elemento = JsonDocument.Parse(json).RootElement.GetProperty(propiedad);
        return elemento.ValueKind switch
        {
            JsonValueKind.True => "True",
            JsonValueKind.False => "False",
            _ => elemento.GetString(),
        };
    }
}
