using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

public sealed class InventarioLocalTests : IAsyncLifetime
{
    private static readonly Guid Almacen = Guid.CreateVersion7();
    private CajaPruebas _caja = null!;
    private Producto _producto = null!;

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync();
        var und = new Unidad("UND", "Unidad", false);
        var detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        _producto = new Producto("TUB-34", null, "Tubo PVC 3/4\"", null, Guid.NewGuid(), null, und.Id, TasaItbis.General, 20);
        _producto.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 145m, null)], detalle.Id);

        await using var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        db.AddRange(und, detalle, _producto);
        db.Configuracion.Add(new ConfiguracionLocal { TerminalId = Guid.CreateVersion7(), NumeroCaja = 2, AlmacenId = Almacen, SecretoProtegido = [1] });
        db.ExistenciasConocidas.Add(new ExistenciaConocida
        {
            ProductoId = _producto.Id, AlmacenId = Almacen, CantidadServidor = 64, VersionServidor = 10, ActualizadaEn = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync() => await _caja.DisposeAsync();

    [Fact]
    public async Task La_existencia_estimada_suma_los_movimientos_pendientes_de_la_caja()
    {
        var inventario = _caja.Obtener<IInventarioLocal>();

        await inventario.RegistrarMovimientoAsync(new MovimientoLocalDto(Guid.CreateVersion7(), _producto.Id, TipoMovimiento.Venta, 6, "Venta 1", "cajero", DateTimeOffset.UtcNow), CancellationToken.None);
        await inventario.RegistrarMovimientoAsync(new MovimientoLocalDto(Guid.CreateVersion7(), _producto.Id, TipoMovimiento.DevolucionVenta, 1, "Devolución", "cajero", DateTimeOffset.UtcNow), CancellationToken.None);

        var existencia = await inventario.ObtenerExistenciaAsync(_producto.Id, CancellationToken.None);

        Assert.Equal(64m, existencia.CantidadServidor);
        Assert.Equal(-5m, existencia.MovimientosPendientes);
        Assert.Equal(59m, existencia.CantidadEstimada);
        Assert.Equal(2, (await inventario.ObtenerPendientesAsync(10, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task La_busqueda_del_catalogo_muestra_la_existencia_estimada()
    {
        await _caja.Obtener<IInventarioLocal>().RegistrarMovimientoAsync(
            new MovimientoLocalDto(Guid.CreateVersion7(), _producto.Id, TipoMovimiento.Venta, 4, "Venta", null, DateTimeOffset.UtcNow), CancellationToken.None);

        var encontrado = Assert.Single(await _caja.Obtener<ICatalogoLocal>().BuscarAsync("tubo", 10, CancellationToken.None));

        Assert.Equal(60m, encontrado.ExistenciaEstimada);
    }

    [Fact]
    public async Task Sin_existencia_conocida_la_estimada_es_solo_lo_local()
    {
        var existencia = await _caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(Guid.CreateVersion7(), CancellationToken.None);

        Assert.Equal(0m, existencia.CantidadEstimada);
        Assert.Null(existencia.ActualizadaEn);
    }
}
