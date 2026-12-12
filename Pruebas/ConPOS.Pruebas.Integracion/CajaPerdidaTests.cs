using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Fase 13, escenario E del flujo 3.23: una caja pierde su base sin respaldo. Se da de baja (libera el puesto de licencia),
/// su bloque de e-NCF se congela y se concilia (los números libres se anulan con ANECF) y la caja reinstalada entra con
/// un UUID nuevo y un bloque nuevo. Lo que no llegó a sincronizarse se considera perdido.
/// </summary>
public sealed class CajaPerdidaTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 1), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task VenderAsync(CajaConectada caja, string codigo)
    {
        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
        await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, 1, producto.UnidadSugeridaId, CancellationToken.None);
        var cobro = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(MetodoPago.Efectivo, 100m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobro.Exitoso, cobro.Error);
    }

    [Fact]
    public async Task La_caja_perdida_se_da_de_baja_su_secuencia_se_concilia_y_la_reinstalada_entra_con_otro_bloque()
    {
        var (producto, almacen) = await Entorno.ProductoAsync("PERDIDA-1", 100m, 20);
        var vieja = await Entorno.CajaListaParaVenderAsync();
        var idVieja = (await vieja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.TerminalId;

        // Dos ventas llegan al servidor; la tercera se hace sin conexión y la caja se pierde antes de enviarla.
        await VenderAsync(vieja, "PERDIDA-1");
        await VenderAsync(vieja, "PERDIDA-1");
        Assert.True((await vieja.SincronizarAsync()).Exitosa);
        vieja.Red.Caido = true;
        await VenderAsync(vieja, "PERDIDA-1");

        // La licencia es de una caja: la reinstalada no puede registrarse mientras la vieja siga activa.
        await using var nueva = await Entorno.CajaAsync();
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var rechazo = await nueva.Obtener<IRegistroCajaService>().RegistrarAsync(servidor.Server.BaseAddress.ToString(), codigo, CancellationToken.None);
        Assert.False(rechazo.Exitoso);
        Assert.Contains("1 de 1", rechazo.Error);

        // ---- El administrador da de baja la caja perdida: su bloque E32 se congela ----
        await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(idVieja, CancellationToken.None));
        var bloque = (await servidor.EjecutarAsync<ISecuenciaService, IReadOnlyList<AsignacionDto>>(s => s.ListarAsignacionesAsync(CancellationToken.None)))
            .Single(a => a.TerminalId == idVieja && a.Tipo == TipoComprobanteFiscal.Consumo);
        Assert.Equal(EstadoAsignacion.Congelada, bloque.Estado);

        // Conciliación: 2 usadas confirmadas; el resto del bloque, libre para anular (la tercera nunca llegó a la DGII).
        var conciliada = await servidor.EjecutarAsync<ISecuenciaService, AsignacionDto>(s => s.ConciliarAsync(bloque.Id, CancellationToken.None));
        Assert.Equal(EstadoAsignacion.Conciliada, conciliada.Estado);
        Assert.Equal(2, conciliada.Usadas);
        Assert.Equal(0, conciliada.Inciertas);
        Assert.Equal((bloque.Desde + 2, bloque.Hasta), (conciliada.AnularDesde!.Value, conciliada.AnularHasta!.Value));

        // ANECF de los números libres, enviado a la DGII.
        servidor.Dgii.Reiniciar();
        await servidor.EjecutarAsync<IFacturacionService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionFiscalDto(AmbienteDgii.Certificacion, servidor.CertificadoServidor.Huella, true), CancellationToken.None));
        var anulacion = await servidor.EjecutarAsync<IFacturacionService, Guid>(s => s.AnularLibresDeAsignacionAsync(bloque.Id, CancellationToken.None));
        await servidor.EjecutarAsync<IFacturacionService, ProcesoFiscalDto>(s => s.ProcesarPendientesAsync(CancellationToken.None));
        Assert.Contains(servidor.Dgii.Llamadas, l => l.Operacion == "ANECF");
        var registrada = (await servidor.EjecutarAsync<IFacturacionService, IReadOnlyList<AnulacionDto>>(s => s.ListarAnulacionesAsync(CancellationToken.None)))
            .Single(a => a.Id == anulacion);
        Assert.Equal((bloque.Desde + 2, bloque.Hasta), (registrada.Desde, registrada.Hasta));

        // ---- La caja vieja ya no puede sincronizar aunque vuelva la red; su venta pendiente queda perdida ----
        vieja.Red.Caido = false;
        var rechazada = await vieja.SincronizarAsync();
        Assert.False(rechazada.Exitosa);
        Assert.Equal(18m, await Entorno.ExistenciaServidorAsync(producto, almacen));
        await vieja.DisposeAsync();

        // ---- La reinstalada usa el puesto liberado, con UUID nuevo y un bloque que no se cruza con el viejo ----
        await Entorno.RegistrarAsync(nueva.Caja);
        Assert.True((await nueva.SincronizarAsync()).Exitosa);
        var idNueva = (await nueva.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.TerminalId;
        Assert.NotEqual(idVieja, idNueva);
        var bloqueNuevo = (await servidor.EjecutarAsync<ISecuenciaService, IReadOnlyList<AsignacionDto>>(s => s.ListarAsignacionesAsync(CancellationToken.None)))
            .Single(a => a.TerminalId == idNueva && a.Tipo == TipoComprobanteFiscal.Consumo);
        Assert.True(bloqueNuevo.Desde > bloque.Hasta || bloqueNuevo.Hasta < bloque.Desde);

        Assert.True((await nueva.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(
            ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
        Assert.True((await nueva.Obtener<ITurnoService>().AbrirAsync(0m, CancellationToken.None)).Exitoso);
        await VenderAsync(nueva, "PERDIDA-1");
        Assert.True((await nueva.SincronizarAsync()).Exitosa);
        Assert.Equal(17m, await Entorno.ExistenciaServidorAsync(producto, almacen));
    }
}
