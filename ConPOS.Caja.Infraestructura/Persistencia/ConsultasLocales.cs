using System.Diagnostics;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// Consultas de los reportes locales. Las fechas se guardan como ticks UTC, así que los rangos se filtran en SQLite;
/// los montos (enteros escalados) se suman en memoria.
/// </summary>
internal sealed class ConsultasLocales(IDbContextFactory<CajaDbContext> fabrica) : IConsultasLocales
{
    public async Task<IReadOnlyList<Venta>> VentasAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Ventas.AsNoTracking().AsSplitQuery().Include(v => v.Lineas).Include(v => v.Pagos)
            .Where(v => v.Fecha >= desde && v.Fecha < hasta).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Devolucion>> DevolucionesAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Devoluciones.AsNoTracking().Include(d => d.Lineas).Where(d => d.Fecha >= desde && d.Fecha < hasta).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Abono>> AbonosAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Abonos.AsNoTracking().Where(a => a.Fecha >= desde && a.Fecha < hasta).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MovimientoCaja>> MovimientosCajaAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.MovimientosCaja.AsNoTracking().Where(m => m.Fecha >= desde && m.Fecha < hasta).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Turno>> TurnosAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Turnos.AsNoTracking().Where(t => t.AbiertoEn >= desde && t.AbiertoEn < hasta).ToListAsync(cancellationToken);
    }
}

/// <summary>Abre archivos y carpetas con el programa predeterminado de Windows (el Explorador para una carpeta).</summary>
internal sealed class ExploradorArchivosWindows : IExploradorArchivos
{
    public void Abrir(string ruta) => Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose();
}
