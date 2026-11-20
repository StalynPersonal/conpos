using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Servicios;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Seguridad;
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
/// El MVP de punta a punta: una caja real (SQLite) y el servidor real (PostgreSQL). La caja recibe el
/// catálogo, vende sin depender del servidor, envía la venta y recibe la existencia actualizada.
/// </summary>
public sealed class SincronizacionCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private const string ClaveCajero = "Cajero12345";

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Catalogo_al_bajar_venta_al_subir_y_existencia_de_vuelta()
    {
        // ---- En el servidor: producto con precio, compra de 100 unidades y un cajero ----
        var (producto, almacen) = await CrearProductoConExistenciaAsync("MVP-1", 100m, 100);
        var rolCajero = (await servidor.EjecutarAsync<IUsuarioService, IReadOnlyList<RolDto>>(s => s.ListarRolesAsync(CancellationToken.None)))
            .Single(r => r.Nombre == Rol.Cajero).Id;
        var cajero = await servidor.EjecutarAsync<IUsuarioService, UsuarioDto>(s => s.CrearAsync(
            new CrearUsuarioDto("cajero1", "Cajero Uno", ClaveCajero, rolCajero, null), CancellationToken.None));

        // ---- La caja se registra y sincroniza: recibe catálogo, usuarios y existencia ----
        await using var caja = await CrearCajaConectadaAsync();
        await RegistrarAsync(caja);
        var motor = caja.Obtener<IMotorSincronizacion>();

        var primera = await motor.SincronizarAhoraAsync(CancellationToken.None);
        Assert.True(primera.Exitosa, primera.Mensaje);
        Assert.True(primera.Recibidos > 0);

        // ---- Asignación de secuencia e-NCF: la caja recibe un bloque de E32 y uno de E31 ----
        Assert.Equal(2, primera.SecuenciasRecibidas);
        var disponibles = await caja.Obtener<ISecuenciasLocales>().ResumirAsync(CancellationToken.None);
        var e32 = disponibles.Single(d => d.Tipo == TipoComprobanteFiscal.Consumo);
        Assert.Equal(500, e32.Restantes);
        Assert.Equal(100, disponibles.Single(d => d.Tipo == TipoComprobanteFiscal.CreditoFiscal).Restantes);

        var catalogo = caja.Obtener<ICatalogoLocal>();
        var enCaja = await catalogo.ObtenerParaVentaAsync("MVP-1", CancellationToken.None);
        Assert.NotNull(enCaja);
        Assert.Equal(100m, (await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None)).CantidadEstimada);

        // ---- Vende sin consultar al servidor ----
        Assert.True((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync("cajero1", ClaveCajero, CancellationToken.None)).Exitoso);
        Assert.True((await caja.Obtener<ITurnoService>().AbrirAsync(500m, CancellationToken.None)).Exitoso);
        Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(enCaja, 3, enCaja.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var venta = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(MetodoPago.Efectivo, 400m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(venta.Exitoso, venta.Error);
        Assert.Equal(97m, (await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None)).CantidadEstimada);
        Assert.Equal(2, await caja.Obtener<IPosLocal>().ContarOperacionesPendientesAsync(CancellationToken.None));

        // ---- Sincroniza: la venta y el turno suben; la existencia confirmada baja ----
        var segunda = await motor.SincronizarAhoraAsync(CancellationToken.None);
        Assert.True(segunda.Exitosa, segunda.Mensaje);
        Assert.Equal(2, segunda.Enviadas);
        Assert.Equal(0, segunda.Pendientes);

        Assert.Equal(97m, await ExistenciaServidorAsync(producto, almacen));
        var recibidas = await servidor.EjecutarAsync<IVentaService, IReadOnlyList<VentaRecibidaDto>>(s => s.ListarRecientesAsync(50, CancellationToken.None));
        var enServidor = Assert.Single(recibidas, v => v.Id == venta.Valor!.Id);
        Assert.Equal(300m, enServidor.Total);
        Assert.Equal(venta.Valor!.Numero, enServidor.Numero);
        Assert.Equal(e32.ProximoENcf, enServidor.ENcf);   // el e-NCF que tomó la caja sin conexión

        // El panel ve el uso confirmado y lo que informó la caja en el latido.
        var asignacion = (await servidor.EjecutarAsync<ISecuenciaService, IReadOnlyList<AsignacionDto>>(s => s.ListarAsignacionesAsync(CancellationToken.None)))
            .Single(a => a.Tipo == TipoComprobanteFiscal.Consumo && NumeroENcf.Formatear(a.Tipo, a.Desde) == e32.ProximoENcf);
        Assert.Equal(1, asignacion.Usadas);
        Assert.Equal(asignacion.Desde, asignacion.UltimaReportada);
        Assert.Equal(0, segunda.SecuenciasRecibidas);   // le quedan 499: no pide más

        var existencia = await caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(producto, CancellationToken.None);
        Assert.Equal(97m, existencia.CantidadServidor);
        Assert.Equal(0m, existencia.MovimientosPendientes);
        Assert.Equal(97m, existencia.CantidadEstimada);

        // ---- Repetir no duplica nada ----
        var tercera = await motor.SincronizarAhoraAsync(CancellationToken.None);
        Assert.True(tercera.Exitosa, tercera.Mensaje);
        Assert.Equal(0, tercera.Enviadas);
        Assert.Equal(97m, await ExistenciaServidorAsync(producto, almacen));

        // ---- Un cambio de precio llega solo; un usuario desactivado pierde la sesión ----
        await CambiarPrecioAsync(producto, "MVP-1", 120m);
        await servidor.EjecutarAsync<IUsuarioService>(s => s.CambiarEstadoAsync(cajero.Id, false, CancellationToken.None));

        var cuarta = await motor.SincronizarAhoraAsync(CancellationToken.None);
        Assert.True(cuarta.Exitosa, cuarta.Mensaje);
        Assert.Equal(240m, (await catalogo.CalcularPrecioAsync(producto, 2, enCaja.UnidadSugeridaId, null, CancellationToken.None)).Total);
        Assert.False(caja.Obtener<ISesionCaja>().HaySesion);
        Assert.False((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync("cajero1", ClaveCajero, CancellationToken.None)).Exitoso);

        // ---- El panel muestra la caja sincronizada y sin pendientes ----
        var configuracion = await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None);
        var terminal = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None)))
            .Single(t => t.Id == configuracion!.TerminalId);
        Assert.NotNull(terminal.UltimaSincronizacion);
        Assert.Equal(0, terminal.OperacionesPendientes);
        Assert.False(terminal.HayHuecoSecuencia);

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        Assert.Equal([1L, 2L], await db.OperacionesRecibidas.Where(o => o.TerminalId == terminal.Id).OrderBy(o => o.Secuencia).Select(o => o.Secuencia).ToListAsync());
    }

    [Fact]
    public async Task Sin_servidor_la_caja_conserva_lo_pendiente_y_lo_envia_despues()
    {
        var (producto, almacen) = await CrearProductoConExistenciaAsync("MVP-2", 50m, 10);
        ClienteInterrumpible? cliente = null;
        await using var caja = await CajaPruebas.CrearAsync(
            s => s.AddSingleton<IClienteServidor>(p => cliente = new ClienteInterrumpible(new ClienteServidorHttp(
                servidor.CreateClient(), p.GetRequiredService<IUbicacionServidor>(), NullLogger<ClienteServidorHttp>.Instance))),
            urlServidor: servidor.Server.BaseAddress.ToString());
        await RegistrarAsync(caja);
        Assert.True((await caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None)).Exitosa);

        Assert.True((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
        Assert.True((await caja.Obtener<ITurnoService>().AbrirAsync(0m, CancellationToken.None)).Exitoso);

        // El servidor "se cae" (la red no responde) y la caja sigue vendiendo.
        cliente!.Caido = true;
        var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("MVP-2", CancellationToken.None))!;
        await caja.Obtener<IVentaEnCurso>().AgregarAsync(enCaja, 4, enCaja.UnidadSugeridaId, CancellationToken.None);
        Assert.True((await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(MetodoPago.Efectivo, 200m, null)], FormatoImpresion.NoImprimir, CancellationToken.None)).Exitoso);

        var sinServidor = await caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None);
        Assert.False(sinServidor.Exitosa);
        Assert.Equal(2, sinServidor.Pendientes);
        Assert.Equal(10m, await ExistenciaServidorAsync(producto, almacen));

        // Vuelve el servidor: se envía todo.
        cliente.Caido = false;
        var reconectada = await caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None);
        Assert.True(reconectada.Exitosa, reconectada.Mensaje);
        Assert.Equal(0, reconectada.Pendientes);
        Assert.Equal(6m, await ExistenciaServidorAsync(producto, almacen));
    }

    [Fact]
    public async Task Al_quedar_pocos_e_ncf_la_caja_pide_otro_bloque_y_sigue_vendiendo_sin_huecos()
    {
        // Bloques pequeños para la prueba: 3 números, pedir más con 1 o menos.
        await servidor.EjecutarAsync<ISecuenciaService>(s => s.GuardarParametroAsync(
            new GuardarParametroSecuenciaDto(TipoComprobanteFiscal.CreditoFiscal, null, true, 3, 1), CancellationToken.None));
        try
        {
            await CrearProductoConExistenciaAsync("MVP-3", 10m, 100);
            await using var caja = await CrearCajaConectadaAsync();
            await RegistrarAsync(caja);
            var motor = caja.Obtener<IMotorSincronizacion>();
            Assert.True((await motor.SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
            Assert.Equal(3, await caja.Obtener<ISecuenciasLocales>().ContarRestantesAsync(TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None));

            Assert.True((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
            Assert.True((await caja.Obtener<ITurnoService>().AbrirAsync(0m, CancellationToken.None)).Exitoso);
            var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("MVP-3", CancellationToken.None))!;
            var encfs = new List<string>();

            for (var i = 0; i < 5; i++)
            {
                var venta = caja.Obtener<IVentaEnCurso>();
                await venta.AgregarAsync(enCaja, 1, enCaja.UnidadSugeridaId, CancellationToken.None);
                venta.EstablecerCliente("Constructora Díaz", "101000002", TipoComprobanteFiscal.CreditoFiscal);
                var cobro = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
                    [new DatosPago(MetodoPago.Efectivo, 20m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
                Assert.True(cobro.Exitoso, cobro.Error);
                var sincronizada = await motor.SincronizarAhoraAsync(CancellationToken.None);
                Assert.True(sincronizada.Exitosa, sincronizada.Mensaje);
            }

            await using var alcance = servidor.Services.CreateAsyncScope();
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            var configuracion = await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None);
            encfs = await db.Ventas.Where(v => v.TerminalId == configuracion!.TerminalId).OrderBy(v => v.Numero).Select(v => v.ENcf!).ToListAsync();
            var asignaciones = await db.AsignacionesSecuencia
                .Where(a => a.TerminalId == configuracion!.TerminalId && a.Tipo == TipoComprobanteFiscal.CreditoFiscal)
                .OrderBy(a => a.Desde).ToListAsync();

            // 5 ventas con 5 e-NCF distintos, repartidos en bloques de 3 que la caja pidió sola.
            Assert.Equal(5, encfs.Distinct().Count());
            Assert.True(asignaciones.Count >= 2);
            Assert.All(encfs, e =>
            {
                Assert.True(NumeroENcf.TryLeer(e, out _, out var n));
                Assert.Contains(asignaciones, a => a.Contiene(n));
            });
            Assert.Equal(5, asignaciones.Sum(a => a.Usadas));
        }
        finally
        {
            await servidor.EjecutarAsync<ISecuenciaService>(s => s.GuardarParametroAsync(
                new GuardarParametroSecuenciaDto(TipoComprobanteFiscal.CreditoFiscal, null, true, 100, 20), CancellationToken.None));
        }
    }

    [Fact]
    public async Task La_venta_se_firma_en_la_caja_llega_a_la_dgii_y_el_estado_vuelve_a_la_caja()
    {
        servidor.Dgii.Reiniciar();
        await servidor.EjecutarAsync<IFacturacionService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionFiscalDto(AmbienteDgii.Certificacion, servidor.CertificadoServidor.Huella, true), CancellationToken.None));
        await CrearProductoConExistenciaAsync("MVP-4", 59m, 20);

        var certificados = new CertificadosPrueba("Caja Integracion");
        await using var caja = await CrearCajaConectadaAsync(certificados);
        await RegistrarAsync(caja);
        var parametros = caja.Obtener<IParametrosLocales>();
        await parametros.GuardarAsync((await parametros.ObtenerAsync(CancellationToken.None)) with { CertificadoHuella = certificados.Huella }, CancellationToken.None);
        var motor = caja.Obtener<IMotorSincronizacion>();
        Assert.True((await motor.SincronizarAhoraAsync(CancellationToken.None)).Exitosa);

        // ---- Venta sin conexión: el e-CF se firma en la caja al cobrar ----
        Assert.True((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
        Assert.True((await caja.Obtener<ITurnoService>().AbrirAsync(0m, CancellationToken.None)).Exitoso);
        var enCaja = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("MVP-4", CancellationToken.None))!;
        await caja.Obtener<IVentaEnCurso>().AgregarAsync(enCaja, 2, enCaja.UnidadSugeridaId, CancellationToken.None);
        var venta = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 200m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(venta.Exitoso, venta.Error);
        Assert.Null(venta.Valor!.AvisoFiscal);

        // ---- Sincroniza: el comprobante sube y el servidor lo verifica ----
        var subida = await motor.SincronizarAhoraAsync(CancellationToken.None);
        Assert.True(subida.Exitosa, subida.Mensaje);
        Assert.Equal(1, subida.ComprobantesEnviados);
        var enServidor = Assert.Single(await servidor.EjecutarAsync<IFacturacionService, IReadOnlyList<ComprobanteResumenDto>>(s => s.ListarAsync(null, 1000, CancellationToken.None)),
            c => c.MontoTotal == 118m && c.Estado == EstadoFiscal.PendienteEnvio);
        Assert.True(enServidor.EsResumen);

        // ---- El servidor lo envía a la DGII (resumen RFCE: respuesta inmediata) ----
        await servidor.EjecutarAsync<IFacturacionService, ProcesoFiscalDto>(s => s.ProcesarPendientesAsync(CancellationToken.None));
        Assert.Contains(servidor.Dgii.Llamadas, l => l.Operacion == "RFCE" && l.ENcf == enServidor.ENcf);

        // ---- La caja recibe el estado y el ambiente ----
        Assert.True((await motor.SincronizarAhoraAsync(CancellationToken.None)).Exitosa);
        var datos = await caja.Obtener<IComprobantesFiscales>().ObtenerParaImpresionAsync(venta.Valor.Id, CancellationToken.None);
        Assert.Equal(EstadoFiscal.Aceptado, datos!.Estado);
        Assert.StartsWith("https://fc.dgii.gov.do/certecf/consultatimbrefc?", datos.UrlQr);
        Assert.Equal(1, (await caja.Obtener<IComprobantesFiscales>().ResumirAsync(CancellationToken.None)).PorEstado[EstadoFiscal.Aceptado]);
    }

    private async Task<(Guid Producto, Guid Almacen)> CrearProductoConExistenciaAsync(string codigo, decimal precio, decimal cantidad)
    {
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        var almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None)))
            .Single(a => a.EsPrincipal).Id;

        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, TasaItbis.General, 0,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, precio, null)]), CancellationToken.None));
        await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, almacen, TipoMovimiento.Compra, cantidad, precio / 2, "Compra inicial", null, DateTimeOffset.UtcNow),
            CancellationToken.None));
        return (producto, almacen);
    }

    private async Task CambiarPrecioAsync(Guid producto, string codigo, decimal precio)
    {
        var detalle = (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(producto, CancellationToken.None)))!;
        var lista = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None)))
            .Single(l => l.EsPredeterminada).Id;
        await servidor.EjecutarAsync<IProductoService>(s => s.ActualizarAsync(producto, new GuardarProductoDto(
            codigo, null, detalle.Nombre, null, detalle.CategoriaId, null, detalle.UnidadBaseId, TasaItbis.General, 0,
            [], [new PrecioDto(lista, 0, precio, null)]), CancellationToken.None));
    }

    private async Task<decimal> ExistenciaServidorAsync(Guid producto, Guid almacen)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == almacen).Select(e => e.Cantidad).SingleAsync();
    }

    private async Task RegistrarAsync(CajaPruebas caja)
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
            (await s.GenerarCodigoRegistroAsync((await s.ListarSucursalesAsync(CancellationToken.None)).First().Id, CancellationToken.None)).Codigo);
        var registro = await caja.Obtener<IRegistroCajaService>().RegistrarAsync(servidor.Server.BaseAddress.ToString(), codigo, CancellationToken.None);
        Assert.True(registro.Exitoso, registro.Error);
    }

    /// <summary>Cliente real que se puede "desconectar" para simular la caída del servidor o de la red.</summary>
    private sealed class ClienteInterrumpible(IClienteServidor real) : IClienteServidor
    {
        private const string SinConexion = "No se pudo conectar con el servidor.";

        public bool Caido { get; set; }

        public Task<ConPOS.Comun.Contratos.Sistema.EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken) =>
            Caido ? Task.FromResult<ConPOS.Comun.Contratos.Sistema.EstadoServidorResponse?>(null) : real.ObtenerEstadoAsync(cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Terminales.RegistrarTerminalResponse>> RegistrarAsync(
            Uri servidor, ConPOS.Comun.Contratos.Terminales.RegistrarTerminalRequest solicitud, CancellationToken cancellationToken) =>
            real.RegistrarAsync(servidor, solicitud, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Terminales.TokenTerminalResponse>> ObtenerTokenAsync(
            ConPOS.Comun.Contratos.Terminales.TokenTerminalRequest solicitud, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Terminales.TokenTerminalResponse>(null, SinConexion))
                  : real.ObtenerTokenAsync(solicitud, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.EnviarOperacionesResponse>> EnviarOperacionesAsync(
            string token, ConPOS.Comun.Contratos.Sincronizacion.EnviarOperacionesRequest solicitud, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.EnviarOperacionesResponse>(null, SinConexion))
                  : real.EnviarOperacionesAsync(token, solicitud, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.CambiosResponse<T>>> ObtenerCambiosAsync<T>(
            string token, string entidad, long desde, int limite, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.CambiosResponse<T>>(null, SinConexion))
                  : real.ObtenerCambiosAsync<T>(token, entidad, desde, limite, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<string>> EnviarLatidoAsync(
            string token, ConPOS.Comun.Contratos.Sincronizacion.LatidoRequest latido, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<string>(null, SinConexion))
                  : real.EnviarLatidoAsync(token, latido, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SecuenciasCajaResponse>> ObtenerSecuenciasAsync(
            string token, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SecuenciasCajaResponse>(null, SinConexion))
                  : real.ObtenerSecuenciasAsync(token, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SolicitarSecuenciaResponse>> SolicitarSecuenciaAsync(
            string token, ConPOS.Comun.Contratos.Secuencias.SolicitarSecuenciaRequest solicitud, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SolicitarSecuenciaResponse>(null, SinConexion))
                  : real.SolicitarSecuenciaAsync(token, solicitud, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EnviarComprobantesResponse>> EnviarComprobantesAsync(
            string token, ConPOS.Comun.Contratos.Fiscal.EnviarComprobantesRequest solicitud, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EnviarComprobantesResponse>(null, SinConexion))
                  : real.EnviarComprobantesAsync(token, solicitud, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EstadosFiscalesResponse>> ConsultarEstadosFiscalesAsync(
            string token, ConPOS.Comun.Contratos.Fiscal.EstadosFiscalesRequest solicitud, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EstadosFiscalesResponse>(null, SinConexion))
                  : real.ConsultarEstadosFiscalesAsync(token, solicitud, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.CotizacionConsultaResponse>> ObtenerCotizacionAsync(
            string token, string numero, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.CotizacionConsultaResponse>(null, SinConexion))
                  : real.ObtenerCotizacionAsync(token, numero, cancellationToken);

        public Task<ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.VentaDevolucionResponse>> ObtenerVentaParaDevolucionAsync(
            string token, string encf, CancellationToken cancellationToken) =>
            Caido ? Task.FromResult(new ConPOS.Caja.Aplicacion.Dtos.ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.VentaDevolucionResponse>(null, SinConexion))
                  : real.ObtenerVentaParaDevolucionAsync(token, encf, cancellationToken);
    }

    private Task<CajaPruebas> CrearCajaConectadaAsync(CertificadosPrueba? certificados = null) =>
        CajaPruebas.CrearAsync(
            s =>
            {
                s.AddSingleton<IClienteServidor>(p => new ClienteServidorHttp(
                    servidor.CreateClient(), p.GetRequiredService<IUbicacionServidor>(), NullLogger<ClienteServidorHttp>.Instance));
                if (certificados is not null)
                {
                    CajaPruebas.Reemplazar<ConPOS.Comun.Fiscal.Firma.IProveedorCertificados>(s, certificados);
                }
            },
            urlServidor: servidor.Server.BaseAddress.ToString());
}
