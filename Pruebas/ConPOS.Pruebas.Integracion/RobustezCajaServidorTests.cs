using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Aplicacion.Servicios;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ISincronizacionService = ConPOS.Servidor.Aplicacion.Interfaces.ISincronizacionService;
using OperacionRechazadaDto = ConPOS.Servidor.Aplicacion.Dtos.OperacionRechazadaDto;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Robustez: una operación que falla por un error técnico no frena la sincronización (se aparta y se reprocesa desde el
/// panel), y la caja no emite comprobantes con el reloj desfasado.
/// </summary>
public sealed class RobustezCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
    }

    public Task DisposeAsync()
    {
        servidor.FallaTecnicaEnMovimientos = false;
        return Task.CompletedTask;
    }

    private static async Task VenderAsync(CajaConectada caja, string codigo)
    {
        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
        Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, 1, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var r = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 100m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(r.Exitoso, r.Error);
    }

    [Fact]
    public async Task El_error_tecnico_aparta_la_operacion_y_las_demas_siguen()
    {
        await Entorno.ProductoAsync("ROB-01", precio: 100m, cantidad: 10);
        await using var caja = await Entorno.CajaListaParaVenderAsync(fondo: 500m);

        servidor.FallaTecnicaEnMovimientos = true;
        Assert.True((await caja.Obtener<ITurnoService>().RegistrarMovimientoAsync(TipoMovimientoCaja.Entrada, 200m, "Cambio", null, CancellationToken.None)).Exitoso);
        await VenderAsync(caja, "ROB-01");

        var sincronizacion = await caja.SincronizarAsync();
        Assert.Equal(1, sincronizacion.Rechazadas);
        Assert.Equal(0, sincronizacion.Pendientes);   // la venta que venía detrás sí entró

        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            Assert.True(await db.Ventas.AnyAsync(v => v.Lineas.Any(l => l.Codigo == "ROB-01")));
        }

        var rechazada = Assert.Single(await caja.Obtener<IAlmacenSincronizacion>().ListarRechazadasAsync(CancellationToken.None));
        Assert.StartsWith("Error técnico", rechazada.Error);
        var enPanel = Assert.Single(await servidor.EjecutarAsync<ISincronizacionService, IReadOnlyList<OperacionRechazadaDto>>(s => s.ListarRechazadasAsync(50, CancellationToken.None)));
        Assert.True(enPanel.ErrorTecnico);

        // La próxima sincronización no cuenta la rechazada como un fallo nuevo.
        Assert.True((await caja.SincronizarAsync()).Exitosa);

        // Mientras la causa siga, reprocesar vuelve a fallar; corregida, entra.
        await Assert.ThrowsAsync<ConPOS.Comun.Dominio.Excepciones.DominioException>(() =>
            servidor.EjecutarAsync<ISincronizacionService, OperacionRechazadaDto>(s => s.ReprocesarAsync(enPanel.Id, CancellationToken.None)));
        servidor.FallaTecnicaEnMovimientos = false;
        var reprocesada = await servidor.EjecutarAsync<ISincronizacionService, OperacionRechazadaDto>(s => s.ReprocesarAsync(enPanel.Id, CancellationToken.None));
        Assert.True(reprocesada.Reprocesada);
        Assert.Empty(await servidor.EjecutarAsync<ISincronizacionService, IReadOnlyList<OperacionRechazadaDto>>(s => s.ListarRechazadasAsync(50, CancellationToken.None)));

        // La caja se entera al sincronizar: ya no la tiene como rechazada.
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Empty(await caja.Obtener<IAlmacenSincronizacion>().ListarRechazadasAsync(CancellationToken.None));
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            Assert.Equal(1, await db.MovimientosCaja.CountAsync(m => m.Motivo == "Cambio" && m.Monto == 200m));
        }
    }

    [Fact]
    public void Los_errores_de_conexion_o_tiempo_de_espera_se_reintentan()
    {
        Assert.True(SincronizacionService.EsTransitorio(new InvalidOperationException("x", new TimeoutException())));
        Assert.True(SincronizacionService.EsTransitorio(new System.Net.Sockets.SocketException()));
        Assert.False(SincronizacionService.EsTransitorio(new NullReferenceException()));
    }

    [Fact]
    public async Task Con_el_reloj_desfasado_la_caja_no_emite_comprobantes()
    {
        await Entorno.ProductoAsync("ROB-02", precio: 100m, cantidad: 10);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var parametros = caja.Obtener<IParametrosLocales>();

        // La sincronización ya midió el reloj (el de pruebas coincide con el del servidor).
        var medido = await parametros.ObtenerAsync(CancellationToken.None);
        Assert.NotNull(medido.DesfaseMedidoEn);
        Assert.True(medido.DesfaseReloj!.Value.Duration() < TimeSpan.FromMinutes(1));

        // Diez minutos adelantado: no cobra, aunque siga sin conexión.
        await parametros.RegistrarDesfaseAsync(TimeSpan.FromMinutes(10), DateTimeOffset.UtcNow, CancellationToken.None);
        caja.Red.Caido = true;
        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("ROB-02", CancellationToken.None))!;
        Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, 1, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var rechazada = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 100m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.False(rechazada.Exitoso);
        Assert.Contains("10 minuto(s) adelantado", rechazada.Error);
        Assert.NotNull(await caja.Obtener<IGuardiaReloj>().MotivoBloqueoAsync(CancellationToken.None));

        // Con la conexión de vuelta, la sincronización mide otra vez y desbloquea.
        caja.Red.Caido = false;
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Null(await caja.Obtener<IGuardiaReloj>().MotivoBloqueoAsync(CancellationToken.None));
        var cobrada = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 100m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobrada.Exitoso, cobrada.Error);
    }
}
