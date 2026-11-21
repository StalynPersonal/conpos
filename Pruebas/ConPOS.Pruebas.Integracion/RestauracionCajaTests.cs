using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Fase 14, escenario E del flujo 3.23 con respaldo: la caja restaura su base desde un respaldo anterior a ventas que ya
/// llegaron al servidor. No emite hasta sincronizar y después continúa sin repetir ningún e-NCF. El respaldo diario
/// también llega al servidor.
/// </summary>
public sealed class RestauracionCajaTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "conpos-respaldos-int-" + Guid.NewGuid().ToString("N"));

    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
        await servidor.EjecutarAsync<IRespaldoService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionRespaldoDto(false, new TimeOnly(23, 0), _carpeta, null, 30), CancellationToken.None));
    }

    public Task DisposeAsync()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }

        return Task.CompletedTask;
    }

    private static async Task<Resultado<VentaRegistradaDto>> VenderAsync(CajaConectada caja)
    {
        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("RESTAURA-1", CancellationToken.None))!;
        await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, 1, producto.UnidadSugeridaId, CancellationToken.None);
        return await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 100m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
    }

    [Fact]
    public async Task La_caja_restaurada_sincroniza_antes_de_vender_y_no_repite_e_ncf()
    {
        var (producto, almacen) = await Entorno.ProductoAsync("RESTAURA-1", 100m, 20);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var terminal = (await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.TerminalId;

        // Venta 1, sincronizada; el respaldo de la caja llega al servidor en esa misma sincronización.
        Assert.True((await VenderAsync(caja)).Exitoso);
        var respaldo = await caja.Obtener<IRespaldosCaja>().RespaldarAhoraAsync(CancellationToken.None);
        var conRespaldo = await caja.SincronizarAsync();
        Assert.True(conRespaldo.Exitosa, conRespaldo.Mensaje);
        Assert.True(caja.Obtener<IRespaldosCaja>().Listar().Single(r => r.Ruta == respaldo.Ruta).Subido, string.Join(" | ", conRespaldo.Avisos ?? []));
        var enServidor = await servidor.EjecutarAsync<IRespaldoService, ResumenRespaldosDto>(s => s.ObtenerAsync(CancellationToken.None));
        Assert.Contains(enServidor.Cajas, a => a.Bytes == respaldo.Bytes); // además del respaldo automático de la primera sincronización

        // Ventas 2 y 3 después del respaldo, ya en el servidor.
        Assert.True((await VenderAsync(caja)).Exitoso);
        Assert.True((await VenderAsync(caja)).Exitoso);
        Assert.True((await caja.SincronizarAsync()).Exitosa);

        // ---- La base se daña y se restaura el respaldo (anterior a las ventas 2 y 3) ----
        Assert.True((await caja.Obtener<IRespaldosCaja>().RestaurarAsync(respaldo.Ruta, CancellationToken.None)).Exitoso);
        var bloqueada = await VenderAsync(caja);
        Assert.False(bloqueada.Exitoso);
        caja.Obtener<IVentaEnCurso>().Limpiar();

        // ---- Sincroniza: el servidor le dice hasta dónde usó su bloque ----
        var sincronizada = await caja.SincronizarAsync();
        Assert.True(sincronizada.Exitosa, sincronizada.Mensaje);
        Assert.Null((await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.RestauradaEn);

        var cuarta = await VenderAsync(caja);
        Assert.True(cuarta.Exitoso, cuarta.Error);
        var final = await caja.SincronizarAsync();
        Assert.True(final.Exitosa, final.Mensaje);
        Assert.Equal(0, final.Rechazadas);

        // El servidor tiene 4 ventas con 4 e-NCF distintos y consecutivos; el inventario descontó 4.
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var encfs = await db.Ventas.Where(v => v.TerminalId == terminal).OrderBy(v => v.Fecha).Select(v => v.ENcf!).ToListAsync();
        Assert.Equal(4, encfs.Distinct().Count());
        var numeros = encfs.Select(e => NumeroENcf.TryLeer(e, out _, out var n) ? n : 0).ToList();
        Assert.Equal(Enumerable.Range(0, 4).Select(i => numeros[0] + i), numeros);
        Assert.Equal(16m, await Entorno.ExistenciaServidorAsync(producto, almacen));
    }
}
