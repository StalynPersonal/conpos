using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Funciones de la caja de punta a punta con el servidor real: anular cotizaciones, elegir las facturas de un abono,
/// suspender y recuperar una venta, dar de alta clientes sin conexión (con deduplicación por documento) y pagar a un
/// suplidor en efectivo desde la caja.
/// </summary>
public sealed class FuncionesCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 10), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task AgregarAsync(CajaConectada caja, string codigo, decimal cantidad)
    {
        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
        var r = await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None);
        Assert.True(r.Exitoso, r.Error);
    }

    private static async Task CobrarAsync(CajaConectada caja, MetodoPago metodo, decimal monto)
    {
        var r = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(metodo, monto, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(r.Exitoso, r.Error);
    }

    [Fact]
    public async Task La_cotizacion_anulada_no_se_factura_y_llega_anulada_al_servidor()
    {
        await Entorno.ProductoAsync("COT-AN", precio: 100m, cantidad: 10);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        await AgregarAsync(caja, "COT-AN", 2);
        var cotizaciones = caja.Obtener<ICotizacionService>();
        var cotizacion = await cotizaciones.CrearDesdeVentaAsync(FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cotizacion.Exitoso, cotizacion.Error);

        Assert.False((await cotizaciones.AnularAsync(cotizacion.Valor!.Id, " ", CancellationToken.None)).Exitoso);   // sin motivo
        Assert.True((await cotizaciones.AnularAsync(cotizacion.Valor.Id, "Compró en otro lugar", CancellationToken.None)).Exitoso);
        Assert.Equal(EstadoCotizacion.Anulada, (await cotizaciones.ListarAsync(CancellationToken.None)).Single(c => c.Id == cotizacion.Valor.Id).Estado);

        var buscada = await cotizaciones.BuscarAsync(cotizacion.Valor.Numero, CancellationToken.None);
        Assert.True(buscada.Exitoso, buscada.Error);
        Assert.False((await cotizaciones.CargarEnVentaAsync(buscada.Valor!, true, CancellationToken.None)).Exitoso);

        Assert.True((await caja.SincronizarAsync()).Exitosa);
        var enServidor = (await servidor.EjecutarAsync<IVentaService, IReadOnlyList<CotizacionResumenDto>>(s => s.ListarCotizacionesAsync(50, CancellationToken.None)))
            .Single(c => c.Id == cotizacion.Valor.Id);
        Assert.Equal(EstadoCotizacion.Anulada, enServidor.Estado);
    }

    [Fact]
    public async Task El_abono_se_aplica_a_la_factura_elegida()
    {
        await Entorno.ProductoAsync("ABO-EL", precio: 100m, cantidad: 50);
        var cliente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
            "Cliente Abono Elegido", "131000078", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, true, 10_000m, 30), CancellationToken.None));
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var registrado = (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!;
        var venta = caja.Obtener<IVentaEnCurso>();

        // Dos facturas a crédito: la vieja de 1,000 y la nueva de 500.
        foreach (var cantidad in new[] { 10m, 5m })
        {
            await venta.EstablecerClienteRegistradoAsync(registrado, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None);
            await AgregarAsync(caja, "ABO-EL", cantidad);
            await CobrarAsync(caja, MetodoPago.Credito, cantidad * 100m);
        }

        var pendientes = await caja.Obtener<IClientesLocales>().CuentasPendientesAsync(cliente, CancellationToken.None);
        Assert.Equal([1000m, 500m], pendientes.Select(c => c.Saldo));
        var nueva = pendientes[1].CuentaId;

        var cobros = caja.Obtener<ICobrosService>();
        Assert.False((await cobros.RegistrarAbonoAsync(cliente, 600m, MetodoPago.Efectivo, null, FormatoImpresion.NoImprimir,
            [new DatosAplicacion(nueva, 600m)], CancellationToken.None)).Exitoso);   // más que su saldo
        var abono = await cobros.RegistrarAbonoAsync(cliente, 500m, MetodoPago.Efectivo, null, FormatoImpresion.NoImprimir,
            [new DatosAplicacion(nueva, 500m)], CancellationToken.None);
        Assert.True(abono.Exitoso, abono.Error);

        // Sin el abono elegido iría a la más antigua; así queda la vieja intacta. En la caja y en el servidor.
        Assert.Equal(1000m, Assert.Single(await caja.Obtener<IClientesLocales>().CuentasPendientesAsync(cliente, CancellationToken.None)).Saldo);
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        var cuenta = Assert.Single(await caja.Obtener<IClientesLocales>().CuentasPendientesAsync(cliente, CancellationToken.None));
        Assert.Equal((1000m, false), (cuenta.Saldo, cuenta.PendienteDeSincronizar));
        Assert.Equal(1000m, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Saldo);
    }

    [Fact]
    public async Task La_venta_suspendida_se_recupera_con_sus_lineas_cliente_y_descuento()
    {
        await Entorno.ProductoAsync("SUS-A", precio: 100m, cantidad: 20);
        await Entorno.ProductoAsync("SUS-B", precio: 50m, cantidad: 20);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var venta = caja.Obtener<IVentaEnCurso>();
        var suspendidas = caja.Obtener<IVentasSuspendidasService>();

        Assert.True(venta.EstablecerCliente("Pedro Martínez", null, TipoComprobanteFiscal.Consumo).Exitoso);
        await AgregarAsync(caja, "SUS-A", 3);
        await AgregarAsync(caja, "SUS-B", 2);
        venta.AplicarDescuento(venta.Lineas[0].Id, 10m, "admin");
        Assert.Equal(370m, venta.Totales.Total);   // 300 - 10 % + 100

        Assert.True((await suspendidas.SuspenderAsync("Fue a buscar el carro", CancellationToken.None)).Exitoso);
        Assert.True(venta.EstaVacia);
        var lista = await suspendidas.ListarAsync(CancellationToken.None);
        Assert.Equal((370m, 2, "Pedro Martínez"), (Assert.Single(lista).Total, lista[0].Articulos, lista[0].Cliente));

        // Mientras tanto, otra venta.
        await AgregarAsync(caja, "SUS-B", 1);
        Assert.False((await suspendidas.RecuperarAsync(lista[0].Id, CancellationToken.None)).Exitoso);   // hay una en curso
        await CobrarAsync(caja, MetodoPago.Efectivo, 50m);

        var recuperada = await suspendidas.RecuperarAsync(lista[0].Id, CancellationToken.None);
        Assert.True(recuperada.Exitoso, recuperada.Error);
        Assert.Equal(("Pedro Martínez", 370m, 10m), (venta.Cliente.Nombre, venta.Totales.Total, venta.Lineas[0].DescuentoPorcentaje));
        Assert.Empty(await suspendidas.ListarAsync(CancellationToken.None));
        await CobrarAsync(caja, MetodoPago.Efectivo, 370m);
    }

    [Fact]
    public async Task El_cliente_creado_sin_conexion_llega_al_servidor_y_si_el_documento_existe_se_une()
    {
        await Entorno.ProductoAsync("CLI-NV", precio: 100m, cantidad: 20);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var alta = caja.Obtener<IClientesCajaService>();
        caja.Red.Caido = true;

        // 1) Nuevo de verdad: el servidor lo crea con el mismo Id.
        var nuevo = await alta.CrearAsync(new DatosClienteNuevoDto("Ferretería Los Primos", "101010101", TipoComprobanteFiscal.CreditoFiscal, "809-555-0300"),
            CancellationToken.None);
        Assert.True(nuevo.Exitoso, nuevo.Error);
        Assert.False((await alta.CrearAsync(new DatosClienteNuevoDto("Otro nombre", "101-01010-1", TipoComprobanteFiscal.Consumo), CancellationToken.None)).Exitoso);
        Assert.Contains(await caja.Obtener<IClientesLocales>().BuscarAsync("primos", 10, CancellationToken.None), c => c.Id == nuevo.Valor!.Id);

        // 2) Mientras la caja está sin conexión, el panel registra a un cliente que la caja todavía no conoce...
        var existente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
            "Inversiones Duarte SRL", "130555555", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, false, 0m, 0), CancellationToken.None));
        // ...y la caja lo da de alta con el mismo RNC y le vende.
        var duplicado = await alta.CrearAsync(new DatosClienteNuevoDto("Inv. Duarte", "130555555", TipoComprobanteFiscal.CreditoFiscal), CancellationToken.None);
        Assert.True(duplicado.Exitoso, duplicado.Error);
        var venta = caja.Obtener<IVentaEnCurso>();
        await venta.EstablecerClienteRegistradoAsync(duplicado.Valor!, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None);
        await AgregarAsync(caja, "CLI-NV", 1);
        await CobrarAsync(caja, MetodoPago.Efectivo, 100m);

        caja.Red.Caido = false;
        var sincronizacion = await caja.SincronizarAsync();
        Assert.True(sincronizacion.Exitosa, sincronizacion.Mensaje);

        var enServidor = await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(nuevo.Valor!.Id, CancellationToken.None));
        Assert.Equal(("Ferretería Los Primos", "101010101"), (enServidor!.Nombre, enServidor.Documento));

        // No hay dos clientes con ese RNC; la venta quedó a nombre del que ya existía.
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            Assert.Equal(1, await db.Clientes.CountAsync(c => c.Documento == "130555555"));
            Assert.Equal(existente, (await db.Ventas.SingleAsync(v => v.Lineas.Any(l => l.Codigo == "CLI-NV"))).ClienteId);
        }

        // En la caja queda solo el del servidor.
        var enCaja = await caja.Obtener<IClientesLocales>().BuscarAsync("130555555", 10, CancellationToken.None);
        Assert.Equal(existente, Assert.Single(enCaja).Id);
    }

    [Fact]
    public async Task El_pago_a_suplidor_desde_la_caja_se_aplica_a_sus_cuentas_por_pagar()
    {
        var suplidor = await servidor.EjecutarAsync<IComprasService, Guid>(s => s.CrearSuplidorAsync(
            new GuardarSuplidorDto("Agua Cristal SRL", "101999888", null, null, null, 30, false, true, Tipo: TipoSuplidor.Gastos), CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<IFinanzasService, IReadOnlyList<CategoriaGastoDto>>(s => s.ListarCategoriasGastoAsync(CancellationToken.None))).First();
        await servidor.EjecutarAsync<IFinanzasService, GastoDto>(s => s.RegistrarGastoAsync(new RegistrarGastoDto(
            categoria.Id, "Botellones de noviembre", null, null, ComprobanteCompra.DelSuplidor, "E310000000789", 1000m, 0m, MetodoPagoGasto.Credito,
            suplidor, null), CancellationToken.None));

        await using var caja = await Entorno.CajaListaParaVenderAsync(fondo: 2000m);
        var enCaja = Assert.Single(await caja.Obtener<IPosLocal>().ListarSuplidoresAsync(CancellationToken.None), s => s.Id == suplidor);
        Assert.Equal("101999888", enCaja.Documento);

        var turnos = caja.Obtener<ITurnoService>();
        Assert.False((await turnos.RegistrarMovimientoAsync(TipoMovimientoCaja.PagoSuplidor, 100m, "Pago", null, null, CancellationToken.None)).Exitoso);
        var pago = await turnos.RegistrarMovimientoAsync(TipoMovimientoCaja.PagoSuplidor, 1200m, "Pago a Agua Cristal", null, suplidor, CancellationToken.None);
        Assert.True(pago.Exitoso, pago.Error);
        var resumen = (await turnos.ObtenerResumenAsync(CancellationToken.None))!;
        Assert.Equal((1200m, 800m), (resumen.Cuadre.PagosSuplidores, resumen.Cuadre.EfectivoEsperado));

        Assert.True((await caja.SincronizarAsync()).Exitosa);

        // Se pagan los 1,000 que debía; los 200 de más quedan como gasto por clasificar.
        var cuentas = await servidor.EjecutarAsync<IFinanzasService, ResumenCuentasPagarDto>(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None));
        Assert.Empty(cuentas.Pendientes);
        Assert.Equal((1000m, MetodoPagoSuplidor.Efectivo), (Assert.Single(cuentas.Pagos).Monto, cuentas.Pagos[0].Metodo));
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var gastos = await servidor.EjecutarAsync<IFinanzasService, ResumenGastosDto>(s => s.ResumirGastosAsync(hoy.AddDays(-1), hoy.AddDays(1), CancellationToken.None));
        Assert.Contains(gastos.Gastos, g => g.PorClasificar && g.Total == 200m);
    }
}
