using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;

namespace ConPOS.Pruebas.Dominio;

public sealed class InventarioTests
{
    private static readonly Guid Producto = Guid.CreateVersion7();
    private static readonly Guid Almacen = Guid.CreateVersion7();
    private static readonly DateTimeOffset Ahora = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static MovimientoInventario Mov(TipoMovimiento tipo, decimal cantidad, decimal? costo = null) =>
        new(Guid.CreateVersion7(), Producto, Almacen, tipo, cantidad, costo, "Prueba", null, Ahora, "admin", null);

    [Fact]
    public void Las_compras_calculan_el_costo_promedio_ponderado()
    {
        var existencia = new Existencia(Producto, Almacen);

        existencia.Aplicar(Mov(TipoMovimiento.Compra, 10, 100m));   // 10 a 100
        existencia.Aplicar(Mov(TipoMovimiento.Compra, 30, 120m));   // (1000 + 3600) / 40 = 115

        Assert.Equal(40m, existencia.Cantidad);
        Assert.Equal(115m, existencia.CostoPromedio);
        Assert.Equal(4600m, existencia.Valor);
    }

    [Fact]
    public void Las_salidas_salen_al_costo_promedio_y_no_lo_cambian()
    {
        var existencia = new Existencia(Producto, Almacen);
        existencia.Aplicar(Mov(TipoMovimiento.Compra, 10, 100m));

        var venta = Mov(TipoMovimiento.Venta, 4);
        existencia.Aplicar(venta);

        Assert.Equal(6m, existencia.Cantidad);
        Assert.Equal(100m, existencia.CostoPromedio);
        Assert.Equal(100m, venta.CostoUnitario);
        Assert.Equal(6m, venta.SaldoDespues);
        Assert.Equal(-4m, venta.CantidadConSigno);
    }

    [Fact]
    public void Puede_quedar_negativa_y_la_siguiente_compra_fija_el_costo()
    {
        var existencia = new Existencia(Producto, Almacen);
        existencia.Aplicar(Mov(TipoMovimiento.Venta, 3));            // venta sin conexión antes de recibir
        Assert.Equal(-3m, existencia.Cantidad);

        existencia.Aplicar(Mov(TipoMovimiento.Compra, 10, 50m));

        Assert.Equal(7m, existencia.Cantidad);
        Assert.Equal(50m, existencia.CostoPromedio);
    }

    [Fact]
    public void Una_entrada_sin_costo_usa_el_promedio_vigente()
    {
        var existencia = new Existencia(Producto, Almacen);
        existencia.Aplicar(Mov(TipoMovimiento.Compra, 10, 80m));

        var ajuste = Mov(TipoMovimiento.AjusteEntrada, 2);
        existencia.Aplicar(ajuste);

        Assert.Equal(80m, existencia.CostoPromedio);
        Assert.Equal(80m, ajuste.CostoUnitario);
    }

    [Fact]
    public void Un_movimiento_de_otro_producto_se_rechaza()
    {
        var existencia = new Existencia(Guid.CreateVersion7(), Almacen);
        Assert.Throws<DominioException>(() => existencia.Aplicar(Mov(TipoMovimiento.Compra, 1, 1m)));
        Assert.Throws<DominioException>(() => Mov(TipoMovimiento.Venta, 0));
    }

    [Fact]
    public void El_conteo_ajusta_contra_la_existencia_al_aplicar()
    {
        var otro = Guid.CreateVersion7();
        var sinContar = Guid.CreateVersion7();
        var conteo = new ConteoInventario(1, Almacen, "Conteo de pinturas");
        conteo.AgregarProducto(Producto, 10);
        conteo.AgregarProducto(otro, 5);
        conteo.AgregarProducto(sinContar, 7);
        conteo.Contar(Producto, 8);
        conteo.Contar(otro, 5);

        // Entre el conteo y la aplicación se vendió 1: la existencia actual es 9.
        var diferencias = conteo.Aplicar(new Dictionary<Guid, decimal> { [Producto] = 9, [otro] = 5 }, "Conteo anual", Ahora);

        Assert.Equal([(Producto, -1m)], diferencias);
        Assert.Equal(EstadoConteo.Aplicado, conteo.Estado);
        Assert.Throws<DominioException>(() => conteo.Contar(Producto, 1));
    }

    [Fact]
    public void La_transferencia_valida_almacenes_y_cantidades_recibidas()
    {
        var destino = Guid.CreateVersion7();
        Assert.Throws<DominioException>(() => new Transferencia(1, Almacen, Almacen, [(Producto, 1m)], Ahora));
        Assert.Throws<DominioException>(() => new Transferencia(1, Almacen, destino, [], Ahora));

        var transferencia = new Transferencia(1, Almacen, destino, [(Producto, 10m)], Ahora);
        Assert.Throws<DominioException>(() => transferencia.Recibir(new Dictionary<Guid, decimal> { [Producto] = 11 }, Ahora));

        transferencia.Recibir(new Dictionary<Guid, decimal> { [Producto] = 9 }, Ahora);
        Assert.Equal(-1m, transferencia.Lineas.Single().Diferencia);
        Assert.Throws<DominioException>(() => transferencia.Cancelar());
    }
}
