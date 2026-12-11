using System.Net;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Cada pantalla del panel se renderiza sin errores con la sesión del administrador.</summary>
public sealed class PanelTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>
{
    [Theory]
    [InlineData("/admin", "Dashboard")]
    [InlineData("/admin/ventas", "Ventas, devoluciones, cotizaciones y notas de débito")]
    [InlineData("/admin/clientes", "Nuevo cliente")]
    [InlineData("/admin/finanzas", "Cuentas por cobrar, cuentas por pagar y gastos consolidados")]
    [InlineData("/admin/compras", "Órdenes de compra y recepción de mercancía")]
    [InlineData("/admin/suplidores", "Nuevo suplidor")]
    [InlineData("/admin/despachos", "Despachos (conduces)")]
    [InlineData("/admin/secuencias", "Registrar rango autorizado")]
    [InlineData("/admin/facturacion", "Las cajas firman cada e-CF")]
    [InlineData("/admin/productos", "Productos y precios")]
    [InlineData("/admin/productos/nuevo", "Nuevo producto")]
    [InlineData("/admin/catalogos", "Catálogos")]
    [InlineData("/admin/promociones", "Ofertas que las cajas aplican solas al vender")]
    [InlineData("/admin/inventario", "Existencias")]
    [InlineData("/admin/inventario/conteos", "Conteos físicos")]
    [InlineData("/admin/inventario/transferencias", "Transferencias entre almacenes")]
    [InlineData("/admin/cajas", "Cajas y sincronización")]
    [InlineData("/admin/usuarios", "Usuarios y permisos")]
    [InlineData("/admin/configuracion", "Licencia")]
    [InlineData("/admin/respaldos", "Copia diaria de la base de datos del servidor")]
    [InlineData("/admin/politicas", "Texto fijo de la empresa que sale impreso en")]
    [InlineData("/admin/reportes", "Reportes consolidados de todas las cajas")]
    public async Task La_pantalla_se_renderiza(string ruta, string textoEsperado, bool ignorarMayusculas = false)
    {
        var cliente = await servidor.CrearClienteAdminAsync();

        var respuesta = await cliente.GetAsync(ruta);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains(textoEsperado, await respuesta.Content.ReadAsStringAsync(),
            ignorarMayusculas ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_ficha_de_un_producto_se_renderiza()
    {
        var cliente = await servidor.CrearClienteAdminAsync();
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var id = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            "BRO-2", null, "Brocha 2 pulgadas", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, TasaItbis.General, 12,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, 95m, null)]), CancellationToken.None));

        var html = await cliente.GetStringAsync($"/admin/productos/{id}");

        Assert.Contains("Brocha 2 pulgadas", html);
        Assert.Contains("Subir imagen", html);                     // la tarjeta de imagen del producto (POS táctil)
        Assert.Contains("mud-switch", html);                       // el interruptor verde/rojo, no un botón
        Assert.DoesNotContain(">Desactivar<", html);
    }
}
