using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Clientes;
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
/// Puntos de fidelidad de punta a punta: la caja los calcula (sin los productos que no acumulan, y lo fiado gana
/// con el abono), el servidor los suma al cliente y la caja ve el saldo antes y después de sincronizar.
/// </summary>
public sealed class PuntosCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 10), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.NotaCredito);
    }

    [Fact]
    public async Task Los_puntos_vencen_a_los_meses_configurados_y_salen_en_el_reporte()
    {
        await servidor.EjecutarAsync<IEmpresaService, ProgramaPuntos>(s => s.GuardarProgramaPuntosAsync(
            new ProgramaPuntos(true, 100m, 1, 5m, 10, 12), CancellationToken.None));
        try
        {
            await Entorno.ProductoAsync("PTS-VE", precio: 100m, cantidad: 100);
            var cliente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
                "Cliente Vencimiento SRL", "131000095", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, false, 0m, 0), CancellationToken.None));
            await using var caja = await Entorno.CajaListaParaVenderAsync();
            var venta = caja.Obtener<IVentaEnCurso>();
            var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("PTS-VE", CancellationToken.None))!;

            // Tres ventas al contado: 20, 5 y 3 puntos.
            var ids = new List<Guid>();
            foreach (var cantidad in new[] { 20m, 5m, 3m })
            {
                var registrado = (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!;
                await venta.EstablecerClienteRegistradoAsync(registrado, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None);
                Assert.True((await venta.AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
                var cobrada = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
                    [new DatosPago(MetodoPago.Efectivo, cantidad * 100m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
                Assert.True(cobrada.Exitoso, cobrada.Error);
                ids.Add(cobrada.Valor!.Id);
            }

            Assert.True((await caja.SincronizarAsync()).Exitosa);
            Assert.Equal(28, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Puntos);

            // La primera es de hace 13 meses (vencida) y la segunda vence en 10 días.
            var ahora = DateTimeOffset.UtcNow;
            await using (var alcance = servidor.Services.CreateAsyncScope())
            {
                var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
                await db.Ventas.Where(v => v.Id == ids[0]).ExecuteUpdateAsync(s => s.SetProperty(v => v.Fecha, ahora.AddMonths(-13)));
                await db.Ventas.Where(v => v.Id == ids[1]).ExecuteUpdateAsync(s => s.SetProperty(v => v.Fecha, ahora.AddMonths(-12).AddDays(10)));
            }

            // El proceso horario del servidor actualiza el saldo y la caja lo recibe.
            Assert.True(await servidor.EjecutarAsync<IClienteService, int>(s => s.ActualizarVencimientoPuntosAsync(CancellationToken.None)) >= 1);
            Assert.Equal(8, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Puntos);
            Assert.True((await caja.SincronizarAsync()).Exitosa);
            // La caja recibe también los que vencen pronto (para el aviso al elegir el cliente).
            var enCaja = (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!;
            Assert.Equal((8, 5), (enCaja.Puntos, enCaja.PuntosPorVencer));

            var puntos = (await servidor.EjecutarAsync<IClienteService, PuntosClienteDto?>(s => s.ObtenerPuntosAsync(cliente, CancellationToken.None)))!;
            Assert.Equal((8, 20, 5, 12), (puntos.Saldo, puntos.Vencidos, puntos.PorVencer, puntos.MesesVencimiento));
            Assert.Contains(puntos.Movimientos, m => m.Concepto.StartsWith("Vencieron") && m.Puntos == -20);

            // Reporte: la fila del cliente con lo vencido, lo por vencer, el saldo y su valor.
            var reporte = await servidor.EjecutarAsync<IReportesService, ConPOS.Comun.Reportes.DocumentoReporte>(s => s.GenerarAsync(
                new SolicitudReporteDto(TipoReporte.PuntosFidelidad, DateOnly.FromDateTime(DateTime.Today), DateOnly.FromDateTime(DateTime.Today)), CancellationToken.None));
            var fila = Assert.Single(reporte.Secciones[0].Filas, f => (string?)f[0] == "Cliente Vencimiento SRL");
            Assert.Equal<object?>([28, 0, 0, 20, 5, 8, 40m], fila.Skip(2).ToList());
        }
        finally
        {
            await servidor.EjecutarAsync<IEmpresaService, ProgramaPuntos>(s => s.GuardarProgramaPuntosAsync(ProgramaPuntos.Inactivo, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Canjea_puntos_como_pago_y_la_devolucion_los_descuenta()
    {
        // 1 punto por cada RD$ 100; cada punto vale RD$ 5; mínimo 10 para canjear.
        await servidor.EjecutarAsync<IEmpresaService, ProgramaPuntos>(s => s.GuardarProgramaPuntosAsync(
            new ProgramaPuntos(true, 100m, 1, 5m, 10, 0), CancellationToken.None));
        try
        {
            await Entorno.ProductoAsync("PTS-CJ", precio: 100m, cantidad: 100);
            var cliente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
                "Cliente Canje SRL", "131000094", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, false, 0m, 0), CancellationToken.None));
            await using var caja = await Entorno.CajaListaParaVenderAsync();
            var venta = caja.Obtener<IVentaEnCurso>();
            var puntoVenta = caja.Obtener<IPuntoVentaService>();
            var clientes = caja.Obtener<IClientesLocales>();
            var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("PTS-CJ", CancellationToken.None))!;

            async Task PrepararAsync(decimal cantidad)
            {
                var registrado = (await clientes.ObtenerAsync(cliente, CancellationToken.None))!;
                await venta.EstablecerClienteRegistradoAsync(registrado, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None);
                Assert.True((await venta.AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
            }

            // Venta 1: 2,000 en efectivo → 20 puntos.
            await PrepararAsync(20);
            var primera = await puntoVenta.CobrarAsync([new DatosPago(MetodoPago.Efectivo, 2000m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
            Assert.True(primera.Exitoso, primera.Error);
            Assert.Equal(20, (await clientes.ObtenerAsync(cliente, CancellationToken.None))!.Puntos);

            // Venta 2 de 300: más puntos de los que tiene, o un monto que no es de puntos enteros, no se acepta.
            await PrepararAsync(3);
            Assert.Contains("solo tiene 20",
                (await puntoVenta.CobrarAsync([new DatosPago(MetodoPago.Puntos, 105m, null), new DatosPago(MetodoPago.Efectivo, 195m, null)],
                    FormatoImpresion.NoImprimir, CancellationToken.None)).Error);
            Assert.Contains("puntos enteros",
                (await puntoVenta.CobrarAsync([new DatosPago(MetodoPago.Puntos, 52m, null), new DatosPago(MetodoPago.Efectivo, 248m, null)],
                    FormatoImpresion.NoImprimir, CancellationToken.None)).Error);

            // Canjea 10 puntos (RD$ 50) y paga 250 en efectivo: lo pagado con puntos no gana → 2 puntos. Saldo 20 − 10 + 2 = 12.
            var segunda = await puntoVenta.CobrarAsync([new DatosPago(MetodoPago.Puntos, 50m, null), new DatosPago(MetodoPago.Efectivo, 250m, null)],
                FormatoImpresion.NoImprimir, CancellationToken.None);
            Assert.True(segunda.Exitoso, segunda.Error);
            Assert.Equal(12, (await clientes.ObtenerAsync(cliente, CancellationToken.None))!.Puntos);

            // Devolución de la mitad de la venta 1: le quita la mitad de los 20 puntos que ganó → saldo 2.
            var devoluciones = caja.Obtener<IDevolucionService>();
            var encontrada = await devoluciones.BuscarVentaAsync(primera.Valor!.Numero, CancellationToken.None);
            Assert.True(encontrada.Exitoso, encontrada.Error);
            var devolucion = await devoluciones.RegistrarAsync(encontrada.Valor!, [new DatosLineaDevolucion(encontrada.Valor!.Lineas[0].LineaVentaId, 10)],
                "Cliente cambió de idea", null, FormatoImpresion.NoImprimir, CancellationToken.None);
            Assert.True(devolucion.Exitoso, devolucion.Error);
            Assert.Equal(2, (await clientes.ObtenerAsync(cliente, CancellationToken.None))!.Puntos);

            Assert.True((await caja.SincronizarAsync()).Exitosa);
            var puntos = (await servidor.EjecutarAsync<IClienteService, PuntosClienteDto?>(s => s.ObtenerPuntosAsync(cliente, CancellationToken.None)))!;
            Assert.Equal(2, puntos.Saldo);
            Assert.Equal([-10, -10, 2, 20], puntos.Movimientos.Select(m => m.Puntos).OrderBy(p => p));
            Assert.Contains(puntos.Movimientos, m => m.Concepto == "Canjeó como pago");
            Assert.Contains(puntos.Movimientos, m => m.Concepto == "Devolución");
            Assert.Equal(2, (await clientes.ObtenerAsync(cliente, CancellationToken.None))!.Puntos);
        }
        finally
        {
            await servidor.EjecutarAsync<IEmpresaService, ProgramaPuntos>(s => s.GuardarProgramaPuntosAsync(ProgramaPuntos.Inactivo, CancellationToken.None));
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task La_venta_y_el_abono_ganan_puntos_sin_los_productos_excluidos()
    {
        // 1 punto por cada RD$ 100; cada punto vale RD$ 5.
        await servidor.EjecutarAsync<IEmpresaService, ProgramaPuntos>(s => s.GuardarProgramaPuntosAsync(
            new ProgramaPuntos(true, 100m, 1, 5m, 10, 0), CancellationToken.None));
        try
        {
            await Entorno.ProductoAsync("PTS-SI", precio: 100m, cantidad: 50);
            var (excluido, _) = await Entorno.ProductoAsync("PTS-NO", precio: 100m, cantidad: 50);
            await using (var alcance = servidor.Services.CreateAsyncScope())
            {
                var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
                (await db.Productos.SingleAsync(p => p.Id == excluido)).CambiarAcumulaPuntos(false);
                await db.SaveChangesAsync();
            }

            var cliente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
                "Cliente Puntos SRL", "131000093", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, true, 10_000m, 30), CancellationToken.None));
            await using var caja = await Entorno.CajaListaParaVenderAsync();
            Assert.True((await caja.Obtener<IParametrosLocales>().ObtenerAsync(CancellationToken.None)).Programa.Activo);

            // Venta de 1,000: la mitad (PTS-NO) no acumula; 600 al contado y 400 a crédito → 600 × 0.5 = 300 → 3 puntos.
            var venta = caja.Obtener<IVentaEnCurso>();
            var registrado = (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!;
            await venta.EstablecerClienteRegistradoAsync(registrado, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None);
            foreach (var codigo in new[] { "PTS-SI", "PTS-NO" })
            {
                var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
                Assert.True((await venta.AgregarAsync(producto, 5, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
            }

            var puntoVenta = caja.Obtener<IPuntoVentaService>();
            var vista = await puntoVenta.PuntosVentaEnCursoAsync(CancellationToken.None);
            Assert.Equal(0.5m, vista!.Value.Porcentaje);
            var cobrada = await puntoVenta.CobrarAsync(
                [new DatosPago(MetodoPago.Efectivo, 600m, null), new DatosPago(MetodoPago.Credito, 400m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
            Assert.True(cobrada.Exitoso, cobrada.Error);

            // Antes de enviar, la caja ya cuenta los puntos ganados aquí.
            Assert.Equal(3, (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!.Puntos);
            Assert.Equal(0.5m, Assert.Single(await caja.Obtener<IClientesLocales>().CuentasPendientesAsync(cliente, CancellationToken.None)).PorcentajePuntos);

            Assert.True((await caja.SincronizarAsync()).Exitosa);
            Assert.Equal(3, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Puntos);

            // Abono de 400 a la factura: también solo la mitad acumula → 2 puntos.
            var abono = await caja.Obtener<ICobrosService>().RegistrarAbonoAsync(cliente, 400m, MetodoPago.Efectivo, null, FormatoImpresion.NoImprimir, CancellationToken.None);
            Assert.True(abono.Exitoso, abono.Error);
            Assert.Equal(5, (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!.Puntos);
            Assert.True((await caja.SincronizarAsync()).Exitosa);

            var puntos = (await servidor.EjecutarAsync<IClienteService, PuntosClienteDto?>(s => s.ObtenerPuntosAsync(cliente, CancellationToken.None)))!;
            Assert.Equal((5, 25m), (puntos.Saldo, puntos.Valor));
            Assert.Equal([2, 3], puntos.Movimientos.Select(m => m.Puntos).OrderBy(p => p));

            // Tras sincronizar, el saldo viene del servidor y no se cuenta dos veces.
            Assert.Equal(5, (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!.Puntos);
        }
        finally
        {
            await servidor.EjecutarAsync<IEmpresaService, ProgramaPuntos>(s => s.GuardarProgramaPuntosAsync(ProgramaPuntos.Inactivo, CancellationToken.None));
        }
    }
}
