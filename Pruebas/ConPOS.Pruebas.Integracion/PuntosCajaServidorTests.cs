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
