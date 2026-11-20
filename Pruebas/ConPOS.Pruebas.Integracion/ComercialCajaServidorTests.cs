using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Servicios;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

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
            "Mercancía dañada", FormaReembolso.RebajaCredito, PinSupervisor, FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(devolucion.Exitoso, devolucion.Error);
        Assert.StartsWith("E34", devolucion.Valor!.ENcf);
        Assert.True((await cajaB.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);

        // ---- Servidor: inventario 50 - 10 + 2, saldo 600 - 200; la caja A se entera del saldo ----
        Assert.Equal(42m, await ExistenciaAsync(producto, almacen));
        Assert.Equal(400m, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Saldo);
        Assert.True((await cajaA.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
        Assert.Equal(400m, (await cajaA.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!.SaldoConocido);

        // ---- Sin servidor, la caja B ya no puede devolver ventas de otra caja ----
        var otraVez = await devoluciones.BuscarVentaAsync("E319999999999", CancellationToken.None);
        Assert.False(otraVez.Exitoso);
    }

    private async Task<(Guid Producto, Guid Almacen)> ProductoAsync(string codigo, decimal precio, decimal cantidad)
    {
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None))).Single(a => a.EsPrincipal).Id;
        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, TasaItbis.General, 0,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, precio, null)]), CancellationToken.None));
        await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, almacen, TipoMovimiento.Compra, cantidad, precio / 2, "Compra inicial", null, DateTimeOffset.UtcNow),
            CancellationToken.None));
        return (producto, almacen);
    }

    private async Task<decimal> ExistenciaAsync(Guid producto, Guid almacen)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == almacen).Select(e => e.Cantidad).SingleAsync();
    }

    private async Task RegistrarAsync(CajaPruebas caja)
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
            (await s.GenerarCodigoRegistroAsync((await s.ListarSucursalesAsync(CancellationToken.None)).First().Id, CancellationToken.None)).Codigo);
        Assert.True((await caja.Obtener<IRegistroCajaService>().RegistrarAsync(servidor.Server.BaseAddress.ToString(), codigo, CancellationToken.None)).Exitoso);
    }

    private Task<CajaPruebas> CajaConectadaAsync() =>
        CajaPruebas.CrearAsync(
            s => s.AddSingleton<IClienteServidor>(p => new ClienteServidorHttp(
                servidor.CreateClient(), p.GetRequiredService<IUbicacionServidor>(), NullLogger<ClienteServidorHttp>.Instance)),
            urlServidor: servidor.Server.BaseAddress.ToString());
}
