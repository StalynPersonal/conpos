using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Promociones de punta a punta (fase 15): se crean en el panel, llegan a la caja real por sincronización, la caja vende
/// sin conexión con la oferta y el servidor registra la venta, baja el inventario y la muestra en el reporte.
/// </summary>
public sealed class PromocionesCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Un_3x2_del_panel_se_vende_sin_conexion_y_el_servidor_lo_registra_y_reporta()
    {
        var hoy = HoraDominicana.Fecha(DateTimeOffset.UtcNow);
        var (producto, almacen) = await Entorno.ProductoAsync("BOMB-3X2", precio: 118m, cantidad: 30, costo: 40m);
        var promocion = await servidor.EjecutarAsync<IPromocionService, GuardadoPromocionDto>(s => s.CrearAsync(new DatosPromocion(
            "3x2 Bombillos", TipoPromocion.LleveNPagueM, hoy.AddDays(-1), hoy.AddDays(30), Promocion.TodosLosDias, null, null, [], [], 0, null, null, 3, 2,
            null, null, null, [new ReglaPromocion(AlcancePromocion.Producto, producto)]), CancellationToken.None));

        await using var caja = await Entorno.CajaListaParaVenderAsync();

        // Sin conexión: la caja aplica la oferta con su copia local.
        caja.Red.Caido = true;
        var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("BOMB-3X2", CancellationToken.None))!;
        var venta = caja.Obtener<IVentaEnCurso>();
        Assert.True((await venta.AgregarAsync(enCaja, 3, enCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        Assert.Equal(("3x2 Bombillos", 236m, 118m), (venta.Lineas[0].PromocionNombre, venta.Totales.Total, venta.Totales.Ahorro));
        var cobrada = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(MetodoPago.Efectivo, 236m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobrada.Exitoso, cobrada.Error);

        // Vuelve la conexión: la venta sube con su promoción.
        caja.Red.Caido = false;
        var sincronizacion = await caja.SincronizarAsync();
        Assert.True(sincronizacion.Exitosa, sincronizacion.Mensaje);
        Assert.Equal(0, sincronizacion.Pendientes);

        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            var guardada = await db.Ventas.AsNoTracking().Include(v => v.Lineas).SingleAsync(v => v.Id == cobrada.Valor!.Id);
            var linea = Assert.Single(guardada.Lineas);
            Assert.Equal((236m, 118m, promocion.Id, "3x2 Bombillos"), (guardada.Total, linea.DescuentoPromocion, linea.PromocionId, linea.PromocionNombre));
        }

        Assert.Equal(27m, await Entorno.ExistenciaServidorAsync(producto, almacen));

        var reporte = await servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
            s.GenerarAsync(new SolicitudReporteDto(TipoReporte.Promociones, hoy, hoy), CancellationToken.None));
        var fila = reporte.Secciones[0].Filas.Single(f => Equals(f[0], "3x2 Bombillos"));
        Assert.Equal([1, 3m, 118m, 200m, 120m], fila.Skip(2).Take(5));   // ventas, unidades, descuento, venta neta, costo
    }
}
