using System.Text;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

/// <summary>Fase 12 en la caja: reportes con los datos locales (sin servidor) y exportación a Excel y PDF.</summary>
public sealed class ReportesCajaTests : IAsyncLifetime
{
    private const string Clave = "Clave12345";
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "conpos-reportes-" + Guid.NewGuid().ToString("N"));
    private CajaPruebas _caja = null!;
    private ListaPrecio _detalle = null!;

    private static DateOnly Hoy => HoraDominicana.Fecha(DateTimeOffset.UtcNow);

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync(s => CajaPruebas.Reemplazar<IImpresoraTermica>(s, new TermicaFalsa()));
        var und = new Unidad("UND", "Unidad", false);
        _detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        var categoria = Guid.CreateVersion7();
        var cemento = new Producto("CEM-425", null, "Cemento gris 42.5 kg", null, categoria, null, und.Id, TasaItbis.General, 0);
        cemento.ReemplazarPrecios([new DatosPrecio(_detalle.Id, 0, 500m, null)], _detalle.Id);
        var clavo = new Producto("CLV-3", null, "Clavo corriente 3\"", null, categoria, null, und.Id, TasaItbis.General, 0);
        clavo.ReemplazarPrecios([new DatosPrecio(_detalle.Id, 0, 10m, null)], _detalle.Id);
        var roles = Rol.CrearRolesIniciales();
        var cajero = new Usuario("cajero", "Juan Pérez", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Cajero).Id);

        await using (var db = await DbAsync())
        {
            db.Configuracion.Add(new ConfiguracionLocal
            {
                TerminalId = Guid.CreateVersion7(), NumeroCaja = 3, EmpresaNombre = "Ferretería X", EmpresaRnc = "101000001",
                SucursalNombre = "Centro", AlmacenId = Guid.CreateVersion7(), SecretoProtegido = [1],
            });
            db.AddRange(und, _detalle, cemento, clavo);
            db.Roles.AddRange(roles);
            db.Usuarios.Add(cajero);
            db.SecuenciasNcf.Add(new SecuenciaLocal
            {
                Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 1, Hasta = 100, Siguiente = 1, Vencimiento = Hoy.AddYears(1),
            });
            await db.SaveChangesAsync();
        }

        await _caja.Obtener<IParametrosLocales>().GuardarAsync(
            ParametrosCajaDto.Predeterminados with { FormatoPredeterminado = FormatoImpresion.Termica80, ImpresoraTermica = "Termica", CarpetaPdf = _carpeta },
            CancellationToken.None);
        Assert.True((await _caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync("cajero", Clave, CancellationToken.None)).Exitoso);
        Assert.True((await _caja.Obtener<ITurnoService>().AbrirAsync(1000m, CancellationToken.None)).Exitoso);

        await VenderAsync("CEM-425", 2, new DatosPago(MetodoPago.Efectivo, 1500m, null));  // 1,000 con 500 de cambio
        await VenderAsync("CLV-3", 10, new DatosPago(MetodoPago.Tarjeta, 100m, "1234"));
    }

    public async Task DisposeAsync()
    {
        await _caja.DisposeAsync();
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private Task<CajaDbContext> DbAsync() => _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();

    private IReportesCaja Reportes => _caja.Obtener<IReportesCaja>();

    private async Task VenderAsync(string codigo, decimal cantidad, DatosPago pago)
    {
        var producto = (await _caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
        Assert.True((await _caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var cobro = await _caja.Obtener<IPuntoVentaService>().CobrarAsync([pago], FormatoImpresion.Termica80, new OpcionesCobro(), CancellationToken.None);
        Assert.True(cobro.Exitoso, cobro.Error);
    }

    [Fact]
    public async Task Los_reportes_son_solo_de_esta_caja_y_advierten_lo_que_falta_enviar()
    {
        var porDia = await Reportes.GenerarAsync(TipoReporteCaja.VentasPorDia, Hoy, Hoy, CancellationToken.None);

        Assert.Equal("Ferretería X · Caja 3", porDia.Empresa);
        Assert.Contains("Solo esta caja (Caja 3): no incluye las operaciones de las demás cajas.", porDia.Avisos);
        Assert.Contains(porDia.Avisos, a => a.EndsWith("operaciones de esta caja todavía no se han enviado al servidor."));
        Assert.Equal([Hoy, 2, 1100m, 0m], porDia.Secciones[0].Filas.Single().Take(4));

        var producto = (await Reportes.GenerarAsync(TipoReporteCaja.VentasPorProducto, Hoy, Hoy, CancellationToken.None)).Secciones[0];
        var cemento = producto.Filas.First();
        Assert.Equal(["CEM-425", "Cemento gris 42.5 kg", 2m, Itbis.Desglosar(1000m, TasaItbis.General).BaseImponible, 1000m], cemento);

        var cobros = (await Reportes.GenerarAsync(TipoReporteCaja.VentasPorFormaPago, Hoy, Hoy, CancellationToken.None)).Secciones[0];
        Assert.Equal(1000m, cobros.Filas.Single(f => Equals(f[0], "Efectivo"))[2]); // 1,500 recibidos − 500 de cambio
        Assert.Equal(100m, cobros.Filas.Single(f => Equals(f[0], "Tarjeta"))[2]);

        var cajero = (await Reportes.GenerarAsync(TipoReporteCaja.VentasPorCajero, Hoy, Hoy, CancellationToken.None)).Secciones[0].Filas.Single();
        Assert.Equal(["cajero", 2, 1100m, 550m], cajero);

        var turno = (await Reportes.GenerarAsync(TipoReporteCaja.Turnos, Hoy, Hoy, CancellationToken.None)).Secciones[0].Filas.Single();
        Assert.Equal(["Juan Pérez", "Abierto", 1000m], [turno[0], turno[2], turno[3]]);

        // Ayer no hubo nada.
        Assert.Empty((await Reportes.GenerarAsync(TipoReporteCaja.VentasPorDia, Hoy.AddDays(-1), Hoy.AddDays(-1), CancellationToken.None)).Secciones[0].Filas);
        await Assert.ThrowsAsync<DominioException>(() => Reportes.GenerarAsync(TipoReporteCaja.VentasPorDia, Hoy, Hoy.AddDays(-1), CancellationToken.None));
    }

    [Fact]
    public async Task La_venta_guarda_la_lista_de_precios_aplicada()
    {
        await using var db = await DbAsync();
        Assert.All(await db.LineasVenta.ToListAsync(), l => Assert.Equal(_detalle.Id, l.ListaPrecioId));
        var operacion = (await _caja.Obtener<IAlmacenSincronizacion>().ObtenerPendientesAsync(100, CancellationToken.None)).First(o => o.Venta is not null);
        Assert.Equal(_detalle.Id, operacion.Venta!.Lineas.Single().ListaPrecioId); // viaja al servidor
    }

    /// <summary>Nada se imprime de verdad en las pruebas.</summary>
    private sealed class TermicaFalsa : IImpresoraTermica
    {
        public Task ImprimirAsync(string impresora, DocumentoTexto documento, bool abrirGaveta, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task AbrirGavetaAsync(string impresora, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task Cada_reporte_se_guarda_en_excel_y_pdf_en_la_carpeta_de_la_caja()
    {
        foreach (var definicion in Reportes.Catalogo)
        {
            var excel = await Reportes.ExportarAsync(definicion.Tipo, Hoy, Hoy, pdf: false, CancellationToken.None);
            var pdf = await Reportes.ExportarAsync(definicion.Tipo, Hoy, Hoy, pdf: true, CancellationToken.None);

            Assert.Equal(Path.Combine(_carpeta, "Reportes"), Path.GetDirectoryName(excel));
            Assert.EndsWith(".xlsx", excel);
            Assert.Equal("PK", Encoding.ASCII.GetString((await File.ReadAllBytesAsync(excel))[..2]));
            Assert.Equal("%PDF", Encoding.ASCII.GetString((await File.ReadAllBytesAsync(pdf))[..4]));
        }
    }
}
