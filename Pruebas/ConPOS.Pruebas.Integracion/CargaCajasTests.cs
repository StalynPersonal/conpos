using System.Diagnostics;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Carga: decenas de cajas reales (SQLite) venden sin conexión el mismo producto y sincronizan todas a la vez con el
/// servidor real. Nada se pierde ni se duplica, la existencia cuadra, los e-NCF no se repiten y el servidor responde a
/// tiempo.
/// </summary>
public sealed class CargaCajasTests(ServidorPruebas servidor, ITestOutputHelper salida) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public const int Cajas = 20;
    public const int VentasPorCaja = 10;

    /// <summary>Todas las cajas suben sus ventas a la vez: el servidor las procesa de a una (candado global).</summary>
    private static readonly TimeSpan MaximoSincronizacion = TimeSpan.FromSeconds(60);

    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: Cajas + 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Veinte_cajas_sincronizan_a_la_vez_sin_perder_ni_duplicar_ventas()
    {
        var (producto, almacen) = await Entorno.ProductoAsync("CARGA-CAJAS", precio: 50m, cantidad: 1000);

        var preparacion = Stopwatch.StartNew();
        var cajas = new List<CajaConectada>();
        try
        {
            for (var i = 0; i < Cajas; i++)
            {
                cajas.Add(await Entorno.CajaListaParaVenderAsync());
            }

            salida.WriteLine($"{Cajas} cajas registradas y sincronizadas en {preparacion.Elapsed.TotalSeconds:N1} s");

            // Todas sin conexión venden a la vez (cada una en su SQLite).
            foreach (var caja in cajas)
            {
                caja.Red.Caido = true;
            }

            await Task.WhenAll(cajas.Select(async caja =>
            {
                var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("CARGA-CAJAS", CancellationToken.None))!;
                for (var v = 0; v < VentasPorCaja; v++)
                {
                    Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(enCaja, 2, enCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);
                    var r = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 100m, null)], FormatoImpresion.NoImprimir,
                        CancellationToken.None);
                    Assert.True(r.Exitoso, r.Error);
                }
            }));

            // Vuelve la red y sincronizan todas al mismo tiempo.
            foreach (var caja in cajas)
            {
                caja.Red.Caido = false;
            }

            var reloj = Stopwatch.StartNew();
            var resultados = await Task.WhenAll(cajas.Select(c => c.SincronizarAsync()));
            var duracion = reloj.Elapsed;
            salida.WriteLine($"{Cajas * VentasPorCaja} ventas de {Cajas} cajas sincronizadas a la vez en {duracion.TotalSeconds:N1} s " +
                             $"({Cajas * VentasPorCaja / duracion.TotalSeconds:N1} ventas por segundo)");

            Assert.All(resultados, r => Assert.True(r.Exitosa, r.Mensaje));
            Assert.All(resultados, r => Assert.Equal(0, r.Pendientes));
            Assert.True(duracion < MaximoSincronizacion, $"La sincronización tardó {duracion.TotalSeconds:N1} s (máximo {MaximoSincronizacion.TotalSeconds} s)");

            // Una segunda vuelta (reintento de todas) no duplica nada.
            Assert.All(await Task.WhenAll(cajas.Select(c => c.SincronizarAsync())), r => Assert.True(r.Exitosa, r.Mensaje));

            await using var alcance = servidor.Services.CreateAsyncScope();
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            var ventas = await db.Ventas.Where(v => v.Lineas.Any(l => l.ProductoId == producto)).Select(v => v.ENcf).ToListAsync();
            Assert.Equal(Cajas * VentasPorCaja, ventas.Count);
            Assert.Equal(ventas.Count, ventas.Distinct().Count());
            Assert.Equal(1000m - Cajas * VentasPorCaja * 2, await Entorno.ExistenciaServidorAsync(producto, almacen));

            // Cada caja termina viendo la existencia real (la de todas).
            var estimada = (await cajas[0].Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None)).CantidadEstimada;
            Assert.Equal(1000m - Cajas * VentasPorCaja * 2, estimada);
        }
        finally
        {
            foreach (var caja in cajas)
            {
                await caja.DisposeAsync();
            }
        }
    }
}
