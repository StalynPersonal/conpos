using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Fase 10 de punta a punta con dos cajas reales (SQLite) y el servidor real (PostgreSQL): venta a crédito
/// en una caja, abono en la otra y devolución de la venta desde la otra caja consultando al servidor.
/// </summary>
public sealed class ComercialCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private const string PinSupervisor = "2468";

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        foreach (var tipo in new[] { TipoComprobanteFiscal.Consumo, TipoComprobanteFiscal.CreditoFiscal, TipoComprobanteFiscal.NotaCredito })
        {
            await servidor.AsegurarRangoAsync(tipo);
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Credito_en_una_caja_abono_en_otra_y_devolucion_consultando_al_servidor()
    {
        var (producto, almacen) = await ProductoAsync("INT-CXC", 100m, 50);
        var cliente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
            "Constructora Integración SRL", "131000077", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, true, 5000m, 30), CancellationToken.None));

        var rolSupervisor = (await servidor.EjecutarAsync<IUsuarioService, IReadOnlyList<RolDto>>(s => s.ListarRolesAsync(CancellationToken.None)))
            .Single(r => r.Nombre == ConPOS.Comun.Dominio.Seguridad.Rol.Supervisor).Id;
        await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.CrearAsync(
            new CrearUsuarioDto($"sup{Guid.NewGuid():N}"[..12], "Supervisora", "Super12345", rolSupervisor, PinSupervisor), CancellationToken.None));

        await using var cajaA = await CajaConectadaAsync();
        await using var cajaB = await CajaConectadaAsync();
        foreach (var caja in new[] { cajaA, cajaB })
        {
            await RegistrarAsync(caja);
            Assert.True((await caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
            Assert.True((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
            Assert.True((await caja.Obtener<ITurnoService>().AbrirAsync(1000m, CancellationToken.None)).Exitoso);
        }

        // ---- Caja A: venta a crédito de 10 (1,000) al cliente registrado ----
        var registradoA = (await cajaA.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!;
        Assert.True(registradoA.CreditoHabilitado);
        var ventaEnCurso = cajaA.Obtener<IVentaEnCurso>();
        await ventaEnCurso.EstablecerClienteRegistradoAsync(registradoA, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None);
        var enCaja = (await cajaA.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("INT-CXC", CancellationToken.None))!;
        await ventaEnCurso.AgregarAsync(enCaja, 10, enCaja.UnidadSugeridaId, CancellationToken.None);
        var venta = await cajaA.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Credito, 1000m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(venta.Exitoso, venta.Error);
        Assert.True((await cajaA.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);

        Assert.Equal(1000m, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Saldo);
        Assert.Equal(1000m, (await cajaA.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!.SaldoConocido);

        // ---- Caja B: recibe la cuenta por cobrar y cobra un abono de 400 ----
        Assert.True((await cajaB.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
        var cuentaEnB = Assert.Single(await cajaB.Obtener<IClientesLocales>().CuentasPendientesAsync(cliente, CancellationToken.None));
        Assert.Equal((1000m, false), (cuentaEnB.Saldo, cuentaEnB.PendienteDeSincronizar));
        var abono = await cajaB.Obtener<ICobrosService>().RegistrarAbonoAsync(cliente, 400m, MetodoPago.Efectivo, null, FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(abono.Exitoso, abono.Error);
        Assert.True((await cajaB.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
        Assert.Equal(600m, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Saldo);

        // ---- Caja B: devolución de 2 de la venta de la caja A (la busca en el servidor por su e-NCF) ----
        string encf;
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            encf = (await alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>().Ventas.SingleAsync(v => v.Id == venta.Valor!.Id)).ENcf!;
        }

        var devoluciones = cajaB.Obtener<IDevolucionService>();
        var encontrada = await devoluciones.BuscarVentaAsync(encf, CancellationToken.None);
        Assert.True(encontrada.Exitoso, encontrada.Error);
        Assert.True(encontrada.Valor!.DeOtraCaja);
        Assert.True(encontrada.Valor.EsCredito);
        var devolucion = await devoluciones.RegistrarAsync(encontrada.Valor, [new DatosLineaDevolucion(encontrada.Valor.Lineas[0].LineaVentaId, 2)],
            "Mercancía dañada", PinSupervisor, FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(devolucion.Exitoso, devolucion.Error);
        Assert.StartsWith("E34", devolucion.Valor!.ENcf);

        // Antes de subirla, la caja B no deja devolver más de lo que queda (10 vendidos − 2 ya devueltos aquí), aunque
        // el servidor todavía no conozca esa devolución y la pantalla se haya buscado antes (doble clic).
        var deMas = await devoluciones.RegistrarAsync(encontrada.Valor, [new DatosLineaDevolucion(encontrada.Valor.Lineas[0].LineaVentaId, 9)],
            "Mercancía dañada", PinSupervisor, FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.False(deMas.Exitoso);
        Assert.Equal(2m, (await devoluciones.BuscarVentaAsync(encf, CancellationToken.None)).Valor!.Lineas[0].Devuelto);
        Assert.True((await cajaB.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
        Assert.Equal(2m, (await devoluciones.BuscarVentaAsync(encf, CancellationToken.None)).Valor!.Lineas[0].Devuelto);

        // ---- Servidor: inventario 50 - 10 + 2. La nota queda como crédito a favor (forma de pago), así que la
        // cuenta por cobrar no se rebaja: el saldo sigue en 600 ----
        Assert.Equal(42m, await ExistenciaAsync(producto, almacen));
        Assert.Equal(600m, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Saldo);
        Assert.True((await cajaA.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
        Assert.Equal(600m, (await cajaA.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!.SaldoConocido);

        // ---- Caja A: paga 100 de una compra con la nota de crédito (200) que emitió la caja B ----
        var notaB = devolucion.Valor.ENcf!;
        var puntoVentaA = cajaA.Obtener<IPuntoVentaService>();
        var saldoEnA = await puntoVentaA.ConsultarNotaCreditoAsync(notaB, CancellationToken.None);
        Assert.True(saldoEnA.Exitoso, saldoEnA.Error);
        Assert.Equal((200m, 200m), (saldoEnA.Valor!.Total, saldoEnA.Valor.Disponible));
        await ventaEnCurso.EstablecerClienteRegistradoAsync(registradoA, TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None);
        await ventaEnCurso.AgregarAsync(enCaja, 1, enCaja.UnidadSugeridaId, CancellationToken.None);
        var conNota = await puntoVentaA.CobrarAsync([new DatosPago(MetodoPago.NotaCredito, 100m, notaB)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(conNota.Exitoso, conNota.Error);
        Assert.Equal(100m, (await puntoVentaA.ConsultarNotaCreditoAsync(notaB, CancellationToken.None)).Valor!.Disponible);
        Assert.True((await cajaA.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);

        // El servidor guardó el pago y le dice a la caja B (la que emitió la nota) que otra caja ya usó 100.
        var vistaDesdeB = await cajaB.Obtener<IConsultasServidor>().ObtenerNotaCreditoAsync(notaB, CancellationToken.None);
        Assert.True(vistaDesdeB.Exitoso, vistaDesdeB.Error);
        Assert.Equal((200m, 100m), (vistaDesdeB.Valor!.Total, vistaDesdeB.Valor.UsadoEnOtrasCajas));
        Assert.Equal(0m, (await cajaA.Obtener<IConsultasServidor>().ObtenerNotaCreditoAsync(notaB, CancellationToken.None)).Valor!.UsadoEnOtrasCajas);

        // ---- Caja A reimprime la nota de crédito de la caja B: no la tiene, la pide al servidor ----
        var numeroB = (await cajaB.Obtener<IDevolucionService>().ListarDelTurnoAsync(CancellationToken.None)).Single().Numero;
        // Aquí no hay impresora PDF: que falle justo al imprimir prueba que la encontró en el servidor y la armó (la
        // impresión de la copia ya la cubren las pruebas de la caja).
        foreach (var texto in new[] { notaB, numeroB })
        {
            var copia = await cajaA.Obtener<IDevolucionService>().ReimprimirAsync(texto, FormatoImpresion.NoImprimir, CancellationToken.None);
            Assert.Contains("no está disponible en este equipo", copia.Mensaje);
        }

        Assert.Contains("No existe la devolución",
            (await cajaA.Obtener<IDevolucionService>().ReimprimirAsync("DEV-9999-000001", FormatoImpresion.NoImprimir, CancellationToken.None)).Mensaje);

        // ---- Recibo de ingreso: la caja B lo encuentra en su lista; la caja A no lo tiene y lo pide al servidor ----
        var numeroRecibo = abono.Valor!.Numero;
        var enListaB = Assert.Single(await cajaB.Obtener<ICobrosService>().BuscarRecibosAsync(registradoA.Nombre, CancellationToken.None));
        Assert.Equal((numeroRecibo, 400m), (enListaB.Numero, enListaB.Monto));
        Assert.Empty(await cajaA.Obtener<ICobrosService>().BuscarRecibosAsync(numeroRecibo, CancellationToken.None));

        var reciboServidor = await cajaA.Obtener<IConsultasServidor>().ObtenerAbonoAsync(numeroRecibo, CancellationToken.None);
        Assert.True(reciboServidor.Exitoso, reciboServidor.Error);
        Assert.Equal((400m, 600m), (reciboServidor.Valor!.Monto, reciboServidor.Valor.SaldoCliente));
        Assert.Equal(400m, Assert.Single(reciboServidor.Valor.Aplicaciones).Monto);
        Assert.NotEqual("—", reciboServidor.Valor.Aplicaciones[0].Factura);

        // Sin impresora PDF aquí: el fallo al imprimir prueba que lo encontró (en B localmente, en A en el servidor) y lo armó.
        Assert.Contains("no está disponible en este equipo",
            (await cajaB.Obtener<ICobrosService>().ReimprimirReciboAsync(enListaB.Id, FormatoImpresion.NoImprimir, CancellationToken.None)).Mensaje);
        Assert.Contains("no está disponible en este equipo",
            (await cajaA.Obtener<ICobrosService>().ReimprimirReciboAsync(numeroRecibo, FormatoImpresion.NoImprimir, CancellationToken.None)).Mensaje);
        Assert.Contains("No existe el recibo",
            (await cajaA.Obtener<ICobrosService>().ReimprimirReciboAsync("RI-9999-000001", FormatoImpresion.NoImprimir, CancellationToken.None)).Mensaje);

        // ---- Sin servidor, la caja B ya no puede devolver ventas de otra caja ----
        var otraVez = await devoluciones.BuscarVentaAsync("E319999999999", CancellationToken.None);
        Assert.False(otraVez.Exitoso);
    }

    [Fact]
    public async Task El_conduce_llega_al_panel_con_las_tildes_que_se_escribieron_en_la_caja()
    {
        await ProductoAsync("INT-CD", 100m, 20);
        await using var caja = await CajaConectadaAsync();
        await RegistrarAsync(caja);
        Assert.True((await caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
        Assert.True((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
        Assert.True((await caja.Obtener<ITurnoService>().AbrirAsync(1000m, CancellationToken.None)).Exitoso);

        var ventaEnCurso = caja.Obtener<IVentaEnCurso>();
        var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("INT-CD", CancellationToken.None))!;
        await ventaEnCurso.AgregarAsync(enCaja, 4, enCaja.UnidadSugeridaId, CancellationToken.None);
        var linea = ventaEnCurso.Lineas.Single();
        var conduce = new DatosConduceDto(DestinoConduce.Domicilio, "Calle José Martí #5, Peña Gómez", "Recepción", "809-555-3030",
            [new LineaConduceEnCurso(linea.Id, 4)]);
        var venta = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, ventaEnCurso.Totales.Total, null)],
            FormatoImpresion.NoImprimir, new OpcionesCobro(null, conduce), CancellationToken.None);
        Assert.True(venta.Exitoso, venta.Error);
        Assert.True((await caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);

        var enPanel = (await servidor.EjecutarAsync<IDespachoService, IReadOnlyList<ConduceDto>>(s => s.ListarAsync(false, CancellationToken.None)))
            .Single(c => c.NumeroVenta == venta.Valor!.Numero);
        Assert.Equal(("Recepción", "Calle José Martí #5, Peña Gómez"), (enPanel.Contacto, enPanel.Direccion));
    }

    private EntornoIntegracion Entorno => new(servidor);

    private Task<(Guid Producto, Guid Almacen)> ProductoAsync(string codigo, decimal precio, decimal cantidad) => Entorno.ProductoAsync(codigo, precio, cantidad);

    private Task<decimal> ExistenciaAsync(Guid producto, Guid almacen) => Entorno.ExistenciaServidorAsync(producto, almacen);

    private Task RegistrarAsync(CajaPruebas caja) => Entorno.RegistrarAsync(caja);

    private async Task<CajaPruebas> CajaConectadaAsync() => (await Entorno.CajaAsync()).Caja;
}
