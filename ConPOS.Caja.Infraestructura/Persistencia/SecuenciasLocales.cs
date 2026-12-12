using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class SecuenciasLocales(IDbContextFactory<CajaDbContext> fabrica, TimeProvider reloj) : ISecuenciasLocales
{
    public async Task<IReadOnlyList<SecuenciaDisponibleDto>> ResumirAsync(CancellationToken cancellationToken)
    {
        var vigentes = await VigentesAsync(null, cancellationToken);
        return vigentes
            .GroupBy(s => s.Tipo)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var actual = g.First();
                return new SecuenciaDisponibleDto(g.Key, g.Sum(s => s.Restantes), NumeroENcf.Formatear(g.Key, actual.Siguiente), actual.Vencimiento);
            })
            .ToList();
    }

    public async Task<long> ContarRestantesAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken) =>
        (await VigentesAsync(tipo, cancellationToken)).Sum(s => s.Restantes);

    public async Task<int> GuardarAsignacionesAsync(IReadOnlyList<AsignacionSecuenciaSync> asignaciones, CancellationToken cancellationToken)
    {
        if (asignaciones.Count == 0)
        {
            return 0;
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var ids = asignaciones.Select(a => a.Id).ToList();
        var conocidas = await db.SecuenciasNcf.Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, cancellationToken);
        var nuevas = asignaciones.Where(a => !conocidas.ContainsKey(a.Id)).ToList();

        // Primer número que se puede emitir según el servidor (después del último que sabe usado).
        static long Minimo(AsignacionSecuenciaSync a) => a.UltimaUsada is { } u ? Math.Clamp(u + 1, a.Desde, a.Hasta + 1) : a.Desde;

        foreach (var a in asignaciones.Where(a => conocidas.ContainsKey(a.Id)))
        {
            var local = conocidas[a.Id];
            local.Siguiente = Math.Max(local.Siguiente, Minimo(a));
        }

        foreach (var a in nuevas)
        {
            db.SecuenciasNcf.Add(new SecuenciaLocal
            {
                Id = a.Id, Tipo = (TipoComprobanteFiscal)a.Tipo, Desde = a.Desde, Hasta = a.Hasta, Siguiente = Minimo(a),
                Vencimiento = a.Vencimiento, RecibidaEn = reloj.GetUtcNow(),
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return nuevas.Count;
    }

    public async Task ConfirmarAlDiaAsync(NumerosCajaSync? ultimosNumeros, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        if (await db.Configuracion.FirstOrDefaultAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken) is not { } configuracion)
        {
            return;
        }

        if (ultimosNumeros is { } n)
        {
            configuracion.UltimaVentaServidor = Math.Max(configuracion.UltimaVentaServidor, n.Venta);
            configuracion.UltimoAbonoServidor = Math.Max(configuracion.UltimoAbonoServidor, n.Abono);
            configuracion.UltimaCotizacionServidor = Math.Max(configuracion.UltimaCotizacionServidor, n.Cotizacion);
            configuracion.UltimaDevolucionServidor = Math.Max(configuracion.UltimaDevolucionServidor, n.Devolucion);
            configuracion.UltimoTurnoServidor = Math.Max(configuracion.UltimoTurnoServidor, n.Turno);
        }

        configuracion.RestauradaEn = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ConsumoSecuenciaSync>> ObtenerConsumoAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.SecuenciasNcf.AsNoTracking()
            .Where(s => s.Siguiente > s.Desde)
            .Select(s => new ConsumoSecuenciaSync(s.Id, s.Siguiente - 1))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Toma el próximo e-NCF del tipo dentro de la transacción de la venta: del bloque vigente que vence
    /// primero. Sin números disponibles, ese tipo de comprobante queda bloqueado.
    /// </summary>
    internal static async Task<(string ENcf, DateOnly Vence)> TomarAsync(
        CajaDbContext db, TipoComprobanteFiscal tipo, DateOnly hoy, CancellationToken cancellationToken)
    {
        if (await db.Configuracion.AnyAsync(c => c.Id == ConfiguracionLocal.IdUnico && c.RestauradaEn != null, cancellationToken))
        {
            throw new DominioException(
                "Esta caja se restauró desde un respaldo: sincronice con el servidor antes de emitir comprobantes (así no se repite ningún e-NCF).");
        }

        var secuencia = await db.SecuenciasNcf
            .Where(s => s.Tipo == tipo && s.Siguiente <= s.Hasta && s.Vencimiento >= hoy)
            .OrderBy(s => s.Vencimiento).ThenBy(s => s.Desde)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DominioException(
                $"No hay e-NCF {TiposComprobante.Codigo(tipo)} ({TiposComprobante.Nombre(tipo)}) disponibles en esta caja. " +
                "Sincronice con el servidor para recibir más o elija otro tipo de comprobante.");

        var encf = NumeroENcf.Formatear(tipo, secuencia.Siguiente);
        secuencia.Siguiente++;
        return (encf, secuencia.Vencimiento);
    }

    private async Task<List<SecuenciaLocal>> VigentesAsync(TipoComprobanteFiscal? tipo, CancellationToken cancellationToken)
    {
        var hoy = HoraDominicana.Fecha(reloj.GetUtcNow());
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.SecuenciasNcf.AsNoTracking()
            .Where(s => s.Siguiente <= s.Hasta && s.Vencimiento >= hoy && (tipo == null || s.Tipo == tipo))
            .OrderBy(s => s.Vencimiento).ThenBy(s => s.Desde)
            .ToListAsync(cancellationToken);
    }
}
