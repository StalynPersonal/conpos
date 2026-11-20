using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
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
/// Fase 13: varias cajas reales (SQLite) contra el servidor real (PostgreSQL). Cuatro cajas sin conexión venden el mismo
/// producto, vuelven a la vez y el inventario central, los e-NCF y los reportes cuadran; los cortes a mitad de la
/// sincronización no duplican nada.
/// </summary>
public sealed class MultiplesCajasTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    private static DateOnly Hoy => HoraDominicana.Fecha(DateTimeOffset.UtcNow);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 20), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<VentaRegistradaDto> VenderAsync(CajaConectada caja, string codigo, decimal cantidad, MetodoPago metodo, decimal monto)
    {
        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
        Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var cobro = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(metodo, monto, metodo == MetodoPago.Efectivo ? null : "REF-1")], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobro.Exitoso, cobro.Error);
        return cobro.Valor!;
    }

    [Fact]
    public async Task Cuatro_cajas_sin_conexion_venden_el_mismo_producto_y_al_volver_todo_cuadra()
    {
        // ---- Servidor: 10 unidades a costo 50, precio 100 con ITBIS ----
        var (producto, almacen) = await Entorno.ProductoAsync("MULTI-1", 100m, 10, costo: 50m);
        var cajas = new List<CajaConectada>();
        try
        {
            for (var i = 0; i < 4; i++)
            {
                cajas.Add(await Entorno.CajaListaParaVenderAsync());
            }

            foreach (var caja in cajas)
            {
                Assert.Equal(10m, (await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None)).CantidadEstimada);
            }

            // ---- Se cae la red de todas y cada una vende 4 unidades (16 en total, solo había 10) ----
            cajas.ForEach(c => c.Red.Caido = true);
            var ventas = new List<VentaRegistradaDto>();
            foreach (var caja in cajas)
            {
                ventas.Add(await VenderAsync(caja, "MULTI-1", 1, MetodoPago.Efectivo, 100m));
                ventas.Add(await VenderAsync(caja, "MULTI-1", 1, MetodoPago.Tarjeta, 100m));
                ventas.Add(await VenderAsync(caja, "MULTI-1", 2, MetodoPago.Efectivo, 500m)); // 300 de cambio

                // Sin servidor: la caja sigue vendiendo, ve su propia existencia y guarda lo pendiente.
                Assert.Equal(6m, (await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None)).CantidadEstimada);
                var fallida = await caja.SincronizarAsync();
                Assert.False(fallida.Exitosa);
                Assert.Equal(4, fallida.Pendientes); // turno abierto + 3 ventas
            }

            Assert.Equal(10m, await Entorno.ExistenciaServidorAsync(producto, almacen));

            // ---- Vuelve la red y las cuatro sincronizan A LA VEZ ----
            cajas.ForEach(c => c.Red.Caido = false);
            var resultados = await Task.WhenAll(cajas.Select(c => c.SincronizarAsync()));
            Assert.All(resultados, r => Assert.True(r.Exitosa, r.Mensaje));
            Assert.All(resultados, r => Assert.Equal(0, r.Pendientes));

            // Inventario central = suma de los movimientos: 10 − 16 = −6 (se permite vender en negativo, con alerta).
            Assert.Equal(-6m, await Entorno.ExistenciaServidorAsync(producto, almacen));
            var kardex = await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<MovimientoDto>>(s => s.KardexAsync(producto, almacen, CancellationToken.None));
            Assert.Equal(12, kardex.Count(m => m.Tipo == TipoMovimiento.Venta));
            Assert.Equal(-6m, kardex.Sum(m => m.CantidadConSigno));
            Assert.All(kardex.Where(m => m.Tipo == TipoMovimiento.Venta), m => Assert.Equal(50m, m.CostoUnitario));

            // Cada venta llegó una sola vez, con un e-NCF distinto y dentro del bloque asignado a su caja.
            var recibidas = (await servidor.EjecutarAsync<IVentaService, IReadOnlyList<VentaRecibidaDto>>(s => s.ListarRecientesAsync(500, CancellationToken.None)))
                .Where(v => ventas.Any(x => x.Id == v.Id)).ToList();
            Assert.Equal(12, recibidas.Count);
            Assert.Equal(12, recibidas.Select(v => v.ENcf).Distinct().Count());
            var asignaciones = (await servidor.EjecutarAsync<ISecuenciaService, IReadOnlyList<AsignacionDto>>(s => s.ListarAsignacionesAsync(CancellationToken.None)))
                .Where(a => a.Tipo == TipoComprobanteFiscal.Consumo).ToList();
            foreach (var venta in recibidas)
            {
                Assert.True(NumeroENcf.TryLeer(venta.ENcf!, out _, out var numero));
                Assert.Single(asignaciones, a => a.NumeroCaja == venta.NumeroCaja && numero >= a.Desde && numero <= a.Hasta);
            }

            Assert.All(recibidas.GroupBy(v => v.NumeroCaja), g => Assert.Equal(3, g.Count()));
            Assert.Equal(12, asignaciones.Where(a => recibidas.Any(v => v.NumeroCaja == a.NumeroCaja)).Sum(a => a.Usadas));

            // ---- Segunda vuelta: cada caja recibe la existencia real y ya no tiene nada pendiente ----
            await Task.WhenAll(cajas.Select(c => c.SincronizarAsync()));
            foreach (var caja in cajas)
            {
                var existencia = await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None);
                Assert.Equal((-6m, 0m, -6m), (existencia.CantidadServidor, existencia.MovimientosPendientes, existencia.CantidadEstimada));
                Assert.Equal(0, (await caja.SincronizarAsync()).Enviadas); // repetir no reenvía nada
            }

            Assert.Equal(-6m, await Entorno.ExistenciaServidorAsync(producto, almacen));

            // ---- Los reportes consolidados ven las 4 cajas, sin avisos de datos faltantes ----
            DocumentoReporte Reporte(TipoReporte tipo) => servidor.EjecutarAsync<IReportesService, DocumentoReporte>(s =>
                s.GenerarAsync(new SolicitudReporteDto(tipo, Hoy, Hoy), CancellationToken.None)).GetAwaiter().GetResult();

            var porProducto = Reporte(TipoReporte.VentasPorProducto);
            Assert.Empty(porProducto.Avisos);
            var fila = porProducto.Secciones[0].Filas.Single(f => Equals(f[0], "MULTI-1"));
            Assert.Equal(16m, fila[3]);
            Assert.Equal(800m, fila[5]); // costo: 16 × 50
            var numerosCaja = recibidas.Select(v => $"Caja {v.NumeroCaja}").Distinct().ToList();
            var porCaja = Reporte(TipoReporte.VentasPorCaja).Secciones[0].Filas.Where(f => numerosCaja.Contains((string)f[0]!)).ToList();
            Assert.Equal(4, porCaja.Count);
            Assert.All(porCaja, f => Assert.Equal((3, 400m), ((int)f[1]!, (decimal)f[2]!)));
            var negativas = Reporte(TipoReporte.Reposicion).Secciones[1].Filas;
            Assert.Contains(negativas, f => Equals(f[0], "MULTI-1") && Equals(f[3], -6m));

            // El panel ve las 4 cajas sincronizadas y sin pendientes.
            var terminales = await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None));
            foreach (var caja in cajas)
            {
                var id = (await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.TerminalId;
                var terminal = terminales.Single(t => t.Id == id);
                Assert.NotNull(terminal.UltimaSincronizacion);
                Assert.Equal((0, 0, false), (terminal.OperacionesPendientes, terminal.OperacionesRechazadas, terminal.HayHuecoSecuencia));
            }
        }
        finally
        {
            foreach (var caja in cajas)
            {
                await caja.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Tres_cajas_sin_conexion_venden_a_credito_y_cobran_abonos_al_mismo_cliente_y_el_saldo_cuadra()
    {
        await Entorno.ProductoAsync("MULTI-CXC", 100m, 100);
        var cliente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
            "Constructora Concurrente SRL", "131000099", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, true, 10_000m, 30), CancellationToken.None));
        var cajas = new List<CajaConectada>();
        try
        {
            for (var i = 0; i < 3; i++)
            {
                cajas.Add(await Entorno.CajaListaParaVenderAsync(1000m));
            }

            // Sin conexión: cada caja le vende 500 a crédito al mismo cliente y le cobra un abono de 200.
            cajas.ForEach(c => c.Red.Caido = true);
            foreach (var caja in cajas)
            {
                var registrado = (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!;
                var venta = caja.Obtener<IVentaEnCurso>();
                Assert.True((await venta.EstablecerClienteRegistradoAsync(registrado, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None)).Exitoso);
                var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("MULTI-CXC", CancellationToken.None))!;
                Assert.True((await venta.AgregarAsync(producto, 5, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
                var credito = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
                    [new DatosPago(MetodoPago.Credito, 500m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
                Assert.True(credito.Exitoso, credito.Error);
                var abono = await caja.Obtener<ICobrosService>().RegistrarAbonoAsync(cliente, 200m, MetodoPago.Efectivo, null, FormatoImpresion.NoImprimir, CancellationToken.None);
                Assert.True(abono.Exitoso, abono.Error);
            }

            // Vuelven y sincronizan a la vez: ningún saldo se pisa.
            cajas.ForEach(c => c.Red.Caido = false);
            Assert.All(await Task.WhenAll(cajas.Select(c => c.SincronizarAsync())), r => Assert.True(r.Exitosa, r.Mensaje));

            var enServidor = (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!;
            Assert.Equal(900m, enServidor.Saldo); // 3 × (500 − 200)
            var estado = (await servidor.EjecutarAsync<IClienteService, EstadoCuentaDto?>(s => s.ObtenerEstadoCuentaAsync(cliente, CancellationToken.None)))!;
            Assert.Equal(3, estado.Pendientes.Count);
            Assert.All(estado.Pendientes, c => Assert.Equal(300m, c.Saldo));

            // Cada caja recibe el saldo consolidado del cliente.
            await Task.WhenAll(cajas.Select(c => c.SincronizarAsync()));
            foreach (var caja in cajas)
            {
                Assert.Equal(900m, (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!.SaldoConocido);
            }
        }
        finally
        {
            foreach (var caja in cajas)
            {
                await caja.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Si_la_respuesta_del_servidor_se_pierde_el_reintento_no_duplica_nada()
    {
        var (producto, almacen) = await Entorno.ProductoAsync("MULTI-2", 50m, 20);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var a = await VenderAsync(caja, "MULTI-2", 2, MetodoPago.Efectivo, 100m);
        var b = await VenderAsync(caja, "MULTI-2", 3, MetodoPago.Efectivo, 150m);

        // El servidor procesa el lote, pero la conexión se corta antes de que llegue la respuesta.
        caja.Red.PerderRespuestaDelEnvio = true;
        var cortada = await caja.SincronizarAsync();
        Assert.False(cortada.Exitosa);
        Assert.Equal(3, cortada.Pendientes); // la caja no sabe que llegaron
        Assert.Equal(15m, await Entorno.ExistenciaServidorAsync(producto, almacen));

        // El reintento envía lo mismo: el servidor responde "ya recibida" y no vuelve a aplicarlo.
        var reintento = await caja.SincronizarAsync();
        Assert.True(reintento.Exitosa, reintento.Mensaje);
        Assert.Equal(0, reintento.Pendientes);
        Assert.Equal(0, reintento.Rechazadas);
        Assert.Equal(15m, await Entorno.ExistenciaServidorAsync(producto, almacen));

        var recibidas = await servidor.EjecutarAsync<IVentaService, IReadOnlyList<VentaRecibidaDto>>(s => s.ListarRecientesAsync(500, CancellationToken.None));
        Assert.Single(recibidas, v => v.Id == a.Id);
        Assert.Single(recibidas, v => v.Id == b.Id);
        var kardex = await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<MovimientoDto>>(s => s.KardexAsync(producto, almacen, CancellationToken.None));
        Assert.Equal(2, kardex.Count(m => m.Tipo == TipoMovimiento.Venta));

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var terminal = (await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.TerminalId;
        Assert.Equal([1L, 2L, 3L], await db.OperacionesRecibidas.Where(o => o.TerminalId == terminal).OrderBy(o => o.Secuencia).Select(o => o.Secuencia).ToListAsync());
    }

    [Fact]
    public async Task Una_caja_con_muchas_ventas_sin_conexion_las_envia_por_lotes_sin_huecos()
    {
        var (producto, almacen) = await Entorno.ProductoAsync("MULTI-3", 10m, 100);
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        caja.Red.Caido = true;
        for (var i = 0; i < 60; i++)
        {
            await VenderAsync(caja, "MULTI-3", 1, MetodoPago.Efectivo, 10m);
        }

        caja.Red.Caido = false;
        var resultado = await caja.SincronizarAsync();

        Assert.True(resultado.Exitosa, resultado.Mensaje);
        Assert.Equal(61, resultado.Enviadas); // turno + 60 ventas, en lotes de 50
        Assert.Equal(0, resultado.Pendientes);
        Assert.Equal(40m, await Entorno.ExistenciaServidorAsync(producto, almacen));

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var terminal = (await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.TerminalId;
        Assert.Equal(Enumerable.Range(1, 61).Select(n => (long)n), await db.OperacionesRecibidas.Where(o => o.TerminalId == terminal).OrderBy(o => o.Secuencia).Select(o => o.Secuencia).ToListAsync());
        var encfs = await db.Ventas.Where(v => v.TerminalId == terminal).OrderBy(v => v.Numero).Select(v => v.ENcf!).ToListAsync();
        var numeros = encfs.Select(e => NumeroENcf.TryLeer(e, out _, out var n) ? n : 0).ToList();
        Assert.Equal(Enumerable.Range(0, 60).Select(i => numeros[0] + i), numeros); // consecutivos, sin huecos
        Assert.False((await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None)))
            .Single(t => t.Id == terminal).HayHuecoSecuencia);
    }
}
