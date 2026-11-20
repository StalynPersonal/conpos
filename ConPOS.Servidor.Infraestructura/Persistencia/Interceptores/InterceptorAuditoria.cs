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
///
/// Orden de versiones (ADR 0009): antes de tomar la primera versión se toma un candado transaccional
/// global (pg_advisory_xact_lock) que dura hasta el COMMIT. Así las versiones se confirman en el mismo
/// orden en que se asignan y una caja que leyó la versión N nunca se pierde un cambio con versión menor
/// que se confirme después. Si no hay transacción, el interceptor abre una y la confirma al terminar.
/// </summary>
public sealed class InterceptorAuditoria(IUsuarioActual usuarioActual, TimeProvider reloj) : SaveChangesInterceptor
{
    /// <summary>Clave del candado de versiones (también lo toma la recepción de operaciones de las cajas).</summary>
    public const long CandadoVersiones = 7_407_001;

    private static readonly HashSet<string> SinAuditoria =
    [
        nameof(EntidadAuditable.CreadoEn), nameof(EntidadAuditable.CreadoPor),
        nameof(EntidadAuditable.ModificadoEn), nameof(EntidadAuditable.ModificadoPor),
        nameof(EntidadSincronizable.ChangeVersion), "UltimaConexion",
        // Datos del latido de las cajas: cambian en cada sincronización y no aportan a la auditoría.
        "UltimaSincronizacion", "OperacionesPendientes", "DesfaseRelojSegundos", "DiscoLibreMb", "UltimaSecuencia",
        // Uso de los bloques de e-NCF: cambia con cada venta recibida y cada latido.
        "Usadas", "UltimaUsada", "UltimaReportada",
        // Saldos de clientes y cuentas por cobrar: cambian con cada venta a crédito, abono o devolución.
        "Saldo", "SaldoAFavor",
    ];

    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    private IDbContextTransaction? _transaccionPropia;

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (_transaccionPropia is { } transaccion)
        {
            _transaccionPropia = null;
            await transaccion.CommitAsync(cancellationToken);
            await transaccion.DisposeAsync();
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (_transaccionPropia is { } transaccion)
        {
            _transaccionPropia = null;
            transaccion.Commit();
            transaccion.Dispose();
        }

        return base.SavedChanges(eventData, result);
    }

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        await DeshacerPropiaAsync();
        await base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        DeshacerPropiaAsync().GetAwaiter().GetResult();
        base.SaveChangesFailed(eventData);
    }

    public override async Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        await DeshacerPropiaAsync();
        await base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    private async Task DeshacerPropiaAsync()
    {
        if (_transaccionPropia is { } transaccion)
        {
            _transaccionPropia = null;
            await transaccion.RollbackAsync();
            await transaccion.DisposeAsync();
        }
    }

    /// <summary>Toma el candado de versiones (una vez por transacción; es reentrante en la misma conexión).</summary>
    private async Task AsegurarCandadoAsync(DbContext contexto, CancellationToken cancellationToken)
    {
        if (contexto.Database.CurrentTransaction is null)
        {
            _transaccionPropia = await contexto.Database.BeginTransactionAsync(cancellationToken);
        }

        await contexto.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({CandadoVersiones})", cancellationToken);
    }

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
        var conCandado = false;

        foreach (var entrada in entradas)
        {
            if (entrada is { State: EntityState.Deleted, Entity: EntidadSincronizable sincronizable })
            {
                entrada.State = EntityState.Modified;
                sincronizable.MarcarEliminado();
                contexto.ChangeTracker.DetectChanges();
            }

            var registro = CrearRegistro(entrada, ahora, autor, info.TerminalId);

            // Lo que no se audita (saldos, datos del latido) igual cambia la réplica de las cajas: también toma versión.
            var huboCambio = registro is not null || HayCambioReplicable(entrada);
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
                if (!conCandado)
                {
                    await AsegurarCandadoAsync(contexto, cancellationToken);
                    conCandado = true;
                }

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

    private static readonly HashSet<string> SinVersion =
    [
        nameof(EntidadAuditable.CreadoEn), nameof(EntidadAuditable.CreadoPor),
        nameof(EntidadAuditable.ModificadoEn), nameof(EntidadAuditable.ModificadoPor), nameof(EntidadSincronizable.ChangeVersion),
    ];

    private static bool HayCambioReplicable(EntityEntry<BaseEntity> entrada) =>
        entrada.State is EntityState.Added or EntityState.Deleted
        || entrada.Properties.Any(p => p.IsModified && !SinVersion.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue));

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
