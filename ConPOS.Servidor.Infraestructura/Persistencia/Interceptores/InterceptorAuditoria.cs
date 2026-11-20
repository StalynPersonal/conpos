using System.Data.Common;
using System.Text.Json;
using ConPOS.Comun.Dominio.Auditoria;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Interceptores;

/// <summary>
/// Al guardar: completa los campos de auditoría, asigna ChangeVersion a las entidades sincronizables,
/// convierte los borrados de entidades sincronizables en borrado lógico y escribe RegistroAuditoria.
/// </summary>
public sealed class InterceptorAuditoria(IUsuarioActual usuarioActual, TimeProvider reloj) : SaveChangesInterceptor
{
    private static readonly HashSet<string> SinAuditoria =
    [
        nameof(EntidadAuditable.CreadoEn), nameof(EntidadAuditable.CreadoPor),
        nameof(EntidadAuditable.ModificadoEn), nameof(EntidadAuditable.ModificadoPor),
        nameof(EntidadSincronizable.ChangeVersion), "UltimaConexion",
    ];

    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            await ProcesarAsync(eventData.Context, cancellationToken);
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            ProcesarAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        }

        return base.SavingChanges(eventData, result);
    }

    private async Task ProcesarAsync(DbContext contexto, CancellationToken cancellationToken)
    {
        contexto.ChangeTracker.DetectChanges();
        var entradas = contexto.ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.Entity is not RegistroAuditoria && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();
        if (entradas.Count == 0)
        {
            return;
        }

        var info = await usuarioActual.ObtenerAsync(cancellationToken);
        var autor = info.Usuario ?? (info.TerminalId is { } terminal ? $"caja:{terminal}" : "sistema");
        var ahora = reloj.GetUtcNow();
        var registros = new List<RegistroAuditoria>();

        foreach (var entrada in entradas)
        {
            if (entrada is { State: EntityState.Deleted, Entity: EntidadSincronizable sincronizable })
            {
                entrada.State = EntityState.Modified;
                sincronizable.MarcarEliminado();
                contexto.ChangeTracker.DetectChanges();
            }

            var registro = CrearRegistro(entrada, ahora, autor, info.TerminalId);
            var huboCambio = registro is not null;
            if (entrada.Entity is INoAuditable)
            {
                registro = null;
            }

            if (entrada.Entity is EntidadAuditable)
            {
                if (entrada.State == EntityState.Added)
                {
                    entrada.Property(nameof(EntidadAuditable.CreadoEn)).CurrentValue = ahora;
                    entrada.Property(nameof(EntidadAuditable.CreadoPor)).CurrentValue = autor;
                }
                else if (entrada.State == EntityState.Modified)
                {
                    entrada.Property(nameof(EntidadAuditable.ModificadoEn)).CurrentValue = ahora;
                    entrada.Property(nameof(EntidadAuditable.ModificadoPor)).CurrentValue = autor;
                }
            }

            if (entrada.Entity is EntidadSincronizable && entrada.State is EntityState.Added or EntityState.Modified && huboCambio)
            {
                entrada.Property(nameof(EntidadSincronizable.ChangeVersion)).CurrentValue =
                    await SiguienteVersionAsync(contexto, cancellationToken);
            }

            if (registro is not null)
            {
                registros.Add(registro);
            }
        }

        contexto.Set<RegistroAuditoria>().AddRange(registros);
    }

    private static RegistroAuditoria? CrearRegistro(EntityEntry<BaseEntity> entrada, DateTimeOffset ahora, string autor, Guid? terminalId)
    {
        var propiedades = entrada.Properties.Where(p => !SinAuditoria.Contains(p.Metadata.Name)).ToList();

        Dictionary<string, object?>? anteriores = null;
        Dictionary<string, object?>? nuevos = null;
        string operacion;

        switch (entrada.State)
        {
            case EntityState.Added:
                operacion = RegistroAuditoria.Crear;
                nuevos = propiedades.ToDictionary(p => p.Metadata.Name, p => Valor(p.Metadata.Name, p.CurrentValue));
                break;
            case EntityState.Deleted:
                operacion = RegistroAuditoria.Eliminar;
                anteriores = propiedades.ToDictionary(p => p.Metadata.Name, p => Valor(p.Metadata.Name, p.OriginalValue));
                break;
            default:
                var modificadas = propiedades.Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue)).ToList();
                if (modificadas.Count == 0)
                {
                    return null;
                }

                operacion = entrada.Entity is EntidadSincronizable { Eliminado: true } && modificadas.Any(p => p.Metadata.Name == nameof(EntidadSincronizable.Eliminado))
                    ? RegistroAuditoria.Eliminar
                    : RegistroAuditoria.Modificar;
                anteriores = modificadas.ToDictionary(p => p.Metadata.Name, p => Valor(p.Metadata.Name, p.OriginalValue));
                nuevos = modificadas.ToDictionary(p => p.Metadata.Name, p => Valor(p.Metadata.Name, p.CurrentValue));
                break;
        }

        return new RegistroAuditoria(
            ahora, autor, terminalId, operacion, entrada.Metadata.ClrType.Name, entrada.Entity.Id,
            anteriores is null ? null : JsonSerializer.Serialize(anteriores, OpcionesJson),
            nuevos is null ? null : JsonSerializer.Serialize(nuevos, OpcionesJson));
    }

    /// <summary>Los hashes y secretos nunca se copian a la auditoría.</summary>
    private static object? Valor(string propiedad, object? valor) =>
        propiedad.Contains("Hash", StringComparison.OrdinalIgnoreCase) || propiedad.Contains("Secreto", StringComparison.OrdinalIgnoreCase)
            ? (valor is null ? null : "***")
            : valor;

    private static async Task<long> SiguienteVersionAsync(DbContext contexto, CancellationToken cancellationToken)
    {
        await contexto.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using DbCommand comando = contexto.Database.GetDbConnection().CreateCommand();
            comando.CommandText = $"SELECT nextval('{ConPOSDbContext.SecuenciaSincronizacion}')";
            comando.Transaction = contexto.Database.CurrentTransaction?.GetDbTransaction();
            return Convert.ToInt64(await comando.ExecuteScalarAsync(cancellationToken));
        }
        finally
        {
            await contexto.Database.CloseConnectionAsync();
        }
    }
}
