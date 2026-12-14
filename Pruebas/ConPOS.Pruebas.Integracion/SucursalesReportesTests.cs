using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Integracion;

/// <summary>Filtro por sucursal en el dashboard y en los reportes de ventas: solo cuentan las cajas de esa sucursal.</summary>
public sealed class SucursalesReportesTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task El_dashboard_y_los_reportes_filtran_por_sucursal()
    {
        await Entorno.ProductoAsync("SUC-01", precio: 100m, cantidad: 50);
        var principal = (await servidor.EjecutarAsync<IEmpresaService, IReadOnlyList<SucursalDetalleDto>>(s => s.ListarSucursalesAsync(CancellationToken.None))).First();
        var norte = await servidor.EjecutarAsync<IEmpresaService, SucursalDetalleDto>(s => s.CrearSucursalAsync("02", "Zz Norte", null, null, null, CancellationToken.None));

        // Caja 1 en la principal (vende 300) y caja 2 en la del norte (vende 100).
        await using var cajaPrincipal = await Entorno.CajaListaParaVenderAsync();
        await using var cajaNorte = await Entorno.CajaAsync();
        var codigo = await servidor.EjecutarAsync<ITerminalService, CodigoRegistroDto>(s => s.GenerarCodigoRegistroAsync(norte.Id, 1, CancellationToken.None));
        Assert.True((await cajaNorte.Obtener<IRegistroCajaService>().RegistrarAsync(servidor.Server.BaseAddress.ToString(), codigo.Codigo, CancellationToken.None)).Exitoso);
        // La caja no pide e-NCF sola: el administrador le asigna sus tramos.
        var configuracionNorte = await cajaNorte.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None);
        await servidor.AsignarSecuenciasInicialesAsync(configuracionNorte!.TerminalId);
        Assert.True((await cajaNorte.SincronizarAsync()).Exitosa);
        Assert.True((await cajaNorte.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
        Assert.True((await cajaNorte.Obtener<ITurnoService>().AbrirAsync(0, CancellationToken.None)).Exitoso);

        foreach (var (caja, cantidad) in new[] { (cajaPrincipal, 3m), (cajaNorte, 1m) })
        {
            var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("SUC-01", CancellationToken.None))!;
            Assert.True((await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
            Assert.True((await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, cantidad * 100m, null)], FormatoImpresion.NoImprimir,
                CancellationToken.None)).Exitoso);
            Assert.True((await caja.SincronizarAsync()).Exitosa);
        }

        var hoy = HoraDominicana.Fecha(DateTimeOffset.UtcNow);
        Assert.Equal(400m, (await servidor.EjecutarAsync<IVentaService, ResumenVentasDto>(s => s.ResumirDiaAsync(hoy, null, CancellationToken.None))).Total);
        Assert.Equal(100m, (await servidor.EjecutarAsync<IVentaService, ResumenVentasDto>(s => s.ResumirDiaAsync(hoy, norte.Id, CancellationToken.None))).Total);
        var dias = await servidor.EjecutarAsync<IVentaService, IReadOnlyList<VentasDiaDto>>(s => s.VentasPorDiaAsync(hoy, 14, principal.Id, CancellationToken.None));
        Assert.Equal(14, dias.Count);
        Assert.Equal((hoy, 300m), (dias[^1].Dia, dias[^1].Total));

        var reporte = await servidor.EjecutarAsync<IReportesService, Comun.Reportes.DocumentoReporte>(s => s.GenerarAsync(
            new SolicitudReporteDto(TipoReporte.VentasPorCaja, hoy, hoy, SucursalId: norte.Id), CancellationToken.None));
        Assert.Contains("Sucursal Zz Norte", reporte.Periodo);
        var filas = reporte.Secciones[0].Filas;
        Assert.Single(filas);
        Assert.Equal("Caja 2", filas[0][0]);

        var todas = await servidor.EjecutarAsync<IReportesService, Comun.Reportes.DocumentoReporte>(s => s.GenerarAsync(
            new SolicitudReporteDto(TipoReporte.VentasPorCaja, hoy, hoy), CancellationToken.None));
        Assert.Equal(2, todas.Secciones[0].Filas.Count);
    }
}
