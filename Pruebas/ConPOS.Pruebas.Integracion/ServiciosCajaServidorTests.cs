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
/// Servicios de punta a punta: el servicio llega a la caja real marcado como tal, se vende sin conexión sin existencia ni
/// movimientos, y al sincronizar el servidor tampoco lo mueve; los bienes de la misma venta sí bajan.
/// </summary>
public sealed class ServiciosCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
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
    public async Task El_servicio_se_vende_sin_conexion_sin_existencia_ni_movimientos_en_la_caja_ni_en_el_servidor()
    {
        var (tubo, almacen) = await Entorno.ProductoAsync("TUBO-SC", precio: 118m, cantidad: 5, costo: 50m);
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var instalacion = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            "INST-SC", null, "Instalación de tubería", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, Comun.Dominio.Catalogo.TasaItbis.General, 0,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, 1180m, null)], EsServicio: true), CancellationToken.None));

        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var inventario = caja.Obtener<IInventarioLocal>();
        var encontrado = (await caja.Obtener<ICatalogoLocal>().BuscarAsync("Instalación de tub", 10, CancellationToken.None)).Single(p => p.Codigo == "INST-SC");
        Assert.Equal((true, (decimal?)null), (encontrado.EsServicio, encontrado.ExistenciaEstimada));   // sin "Disp."
        Assert.Empty(await inventario.FaltantesAsync([(instalacion, 3m)], CancellationToken.None));   // nunca falta

        // Sin conexión: 1 instalación + 2 tubos. Solo bajan los tubos.
        caja.Red.Caido = true;
        var venta = caja.Obtener<IVentaEnCurso>();
        var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("INST-SC", CancellationToken.None))!;
        Assert.True(enCaja.EsServicio);
        Assert.True((await venta.AgregarAsync(enCaja, 1, enCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var tuboEnCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("TUBO-SC", CancellationToken.None))!;
        Assert.True((await venta.AgregarAsync(tuboEnCaja, 2, tuboEnCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var cobrada = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(MetodoPago.Efectivo, 1416m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobrada.Exitoso, cobrada.Error);
        Assert.Equal(3m, (await inventario.ObtenerExistenciaAsync(tubo, CancellationToken.None)).CantidadEstimada);
        Assert.Equal(0m, (await inventario.ObtenerExistenciaAsync(instalacion, CancellationToken.None)).MovimientosPendientes);

        // Vuelve la conexión: el servidor baja los tubos, no la instalación, y guarda la línea como servicio.
        caja.Red.Caido = false;
        var sincronizacion = await caja.SincronizarAsync();
        Assert.True(sincronizacion.Exitosa, sincronizacion.Mensaje);
        Assert.Equal(3m, await Entorno.ExistenciaServidorAsync(tubo, almacen));
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        Assert.False(await db.MovimientosInventario.AnyAsync(m => m.ProductoId == instalacion));
        Assert.False(await db.Existencias.AnyAsync(e => e.ProductoId == instalacion));
        var linea = await db.Ventas.AsNoTracking().SelectMany(v => v.Lineas).SingleAsync(l => l.ProductoId == instalacion);
        Assert.True(linea.EsServicio);
    }
}
