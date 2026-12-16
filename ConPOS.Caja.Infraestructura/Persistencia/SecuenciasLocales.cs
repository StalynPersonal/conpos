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

    /// <summary>
    /// Guarda los tramos que el servidor tiene asignados a esta caja. La lista es completa: lo que el panel cambió
    /// (recortar, ampliar o mover un tramo) se copia aquí, y lo que ya no viene (quitado, conciliado) deja de usarse.
    /// Sin esto la caja seguía con el rango viejo y podía emitir los mismos e-NCF que otra caja.
    /// Toma el bloqueo de escritura de la venta: si no, una venta en curso y esta actualización podían pisarse el puntero.
    /// </summary>
    public async Task<int> GuardarAsignacionesAsync(IReadOnlyList<AsignacionSecuenciaSync> asignaciones, CancellationToken cancellationToken)
    {
        await PosLocal.Escritura.WaitAsync(cancellationToken);
        try
        {
            await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
            var locales = await db.SecuenciasNcf.ToDictionaryAsync(s => s.Id, cancellationToken);
            var delServidor = asignaciones.Select(a => a.Id).ToHashSet();

            // Primer número que se puede emitir según el servidor (después del último que sabe usado).
            static long Minimo(AsignacionSecuenciaSync a) => a.UltimaUsada is { } u ? Math.Clamp(u + 1, a.Desde, a.Hasta + 1) : a.Desde;

            var nuevas = 0;
            foreach (var a in asignaciones)
            {
                if (locales.TryGetValue(a.Id, out var local))
                {
                    local.Desde = a.Desde;
                    local.Hasta = a.Hasta;
                    local.Vencimiento = a.Vencimiento;
                    // Nunca hacia atrás: lo que la caja ya emitió no se vuelve a emitir.
                    local.Siguiente = Math.Max(local.Siguiente, Minimo(a));
                    continue;
                }

                db.SecuenciasNcf.Add(new SecuenciaLocal
                {
                    Id = a.Id, Tipo = (TipoComprobanteFiscal)a.Tipo, Desde = a.Desde, Hasta = a.Hasta, Siguiente = Minimo(a),
                    Vencimiento = a.Vencimiento, RecibidaEn = reloj.GetUtcNow(),
                });
                nuevas++;
            }

            // Tramos que el servidor ya no le asigna: sin usar, se borran; usados, se cierran en lo ya emitido
            // (el consumo que falta por reportar sigue saliendo igual: Siguiente − 1).
            foreach (var local in locales.Values.Where(l => !delServidor.Contains(l.Id)))
            {
                if (local.Siguiente <= local.Desde)
                {
                    db.SecuenciasNcf.Remove(local);
                }
                else
                {
                    local.Hasta = Math.Min(local.Hasta, local.Siguiente - 1);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            return nuevas;
        }
        finally
        {
            PosLocal.Escritura.Release();
        }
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
            configuracion.UltimoConduceServidor = Math.Max(configuracion.UltimoConduceServidor, n.Conduce);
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
                "Pida al administrador que la asigne en el panel (Secuencias e-NCF) y sincronice, o elija otro tipo de comprobante.");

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
