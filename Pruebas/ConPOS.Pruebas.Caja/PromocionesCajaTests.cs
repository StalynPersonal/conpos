using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Fiscal.Firma;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

/// <summary>Promociones en la caja (fase 15) contra SQLite real: llegan por sincronización y se aplican sin conexión.</summary>
public sealed class PromocionesCajaTests : IAsyncLifetime
{
    private const string Clave = "Clave12345";
    private const string PinSupervisor = "4321";
    private static readonly DateOnly Vence = DateOnly.FromDateTime(DateTime.Today.AddYears(1));

    private readonly TermicaFalsa _termica = new();
    private readonly CertificadosPrueba _certificados = new("Caja Promociones");
    private readonly string _carpetaPdf = Path.Combine(Path.GetTempPath(), "conpos-caja-pruebas", "pdf-" + Guid.NewGuid().ToString("N"));
    private CajaPruebas _caja = null!;
    private Producto _bombillo = null!, _clavo = null!, _martillo = null!;
    private long _version = 100;

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync(s =>
        {
            CajaPruebas.Reemplazar<IImpresoraTermica>(s, _termica);
            CajaPruebas.Reemplazar<IProveedorCertificados>(s, _certificados);
        });

        var und = new Unidad("UND", "Unidad", false);
        var detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        var electricos = Guid.CreateVersion7();
        var herramientas = Guid.CreateVersion7();
        _bombillo = new Producto("BOM-9W", null, "Bombillo LED 9W", null, electricos, null, und.Id, TasaItbis.General, 0);
        _bombillo.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 100m, null)], detalle.Id);
        _clavo = new Producto("CLV-3", null, "Clavo corriente 3\"", null, herramientas, null, und.Id, TasaItbis.General, 0);
        _clavo.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 10m, null)], detalle.Id);
        _martillo = new Producto("MAR-16", null, "Martillo 16 oz", null, herramientas, null, und.Id, TasaItbis.General, 0);
        _martillo.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 500m, null)], detalle.Id);

        var roles = Rol.CrearRolesIniciales();
        var cajero = new Usuario("cajero", "Juan Pérez", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Cajero).Id);
        var supervisor = new Usuario("supervisor", "María Díaz", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Supervisor).Id);
        supervisor.EstablecerPin(HasherContrasena.Hash(PinSupervisor));

        await using var db = await DbAsync();
        db.Configuracion.Add(new ConfiguracionLocal
        {
            TerminalId = Guid.CreateVersion7(), NumeroCaja = 3, EmpresaNombre = "Ferretería X", EmpresaRnc = "101000001",
            SucursalId = Guid.CreateVersion7(), SucursalNombre = "Centro", AlmacenId = Guid.CreateVersion7(), SecretoProtegido = [1],
        });
        db.AddRange(und, detalle, _bombillo, _clavo, _martillo);
        db.Roles.AddRange(roles);
        db.Usuarios.AddRange(cajero, supervisor);
        db.SecuenciasNcf.Add(new SecuenciaLocal
        {
            Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 1, Hasta = 500, Siguiente = 1, Vencimiento = Vence,
        });
        await db.SaveChangesAsync();

        await _caja.Obtener<IParametrosLocales>().GuardarAsync(
            ParametrosCajaDto.Predeterminados with { FormatoPredeterminado = FormatoImpresion.Termica77, ImpresoraTermica = "Termica Prueba", CarpetaPdf = _carpetaPdf },
            CancellationToken.None);

        Assert.True((await _caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync("cajero", Clave, CancellationToken.None)).Exitoso);
        Assert.True((await _caja.Obtener<ITurnoService>().AbrirAsync(1000m, CancellationToken.None)).Exitoso);
    }

    public async Task DisposeAsync()
    {
        await _caja.DisposeAsync();
        if (Directory.Exists(_carpetaPdf))
        {
            Directory.Delete(_carpetaPdf, recursive: true);
        }
    }

    private IVentaEnCurso Venta => _caja.Obtener<IVentaEnCurso>();
    private IPuntoVentaService PuntoVenta => _caja.Obtener<IPuntoVentaService>();

    private async Task<CajaDbContext> DbAsync() => await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();

    /// <summary>Lo que baja del servidor en la sincronización (misma ruta que usa SincronizacionService).</summary>
    private async Task<PromocionSync> ReplicarAsync(
        Guid id, string nombre, TipoPromocion tipo, IReadOnlyList<ReglaPromocionSync> reglas, int? n = null, int? m = null, decimal? porcentaje = null,
        decimal? montoMinimo = null, bool activa = true)
    {
        var sync = new PromocionSync(id, nombre, (int)tipo, DateOnly.FromDateTime(DateTime.Today.AddDays(-1)), null, Promocion.TodosLosDias, null, null,
            [], [], 0, null, porcentaje, n, m, null, montoMinimo, null, reglas, activa, ++_version, false);
        Assert.Equal(1, await _caja.Obtener<IAlmacenSincronizacion>().AplicarAsync(EntidadesSincronizadas.Promociones, [sync], CancellationToken.None));
        return sync;
    }

    private Task<PromocionSync> TresPorDosAsync(Guid? id = null, bool activa = true) =>
        ReplicarAsync(id ?? Guid.CreateVersion7(), "3x2 Bombillos", TipoPromocion.LleveNPagueM,
            [new ReglaPromocionSync((int)AlcancePromocion.Producto, _bombillo.Id, null, 1, false)], n: 3, m: 2, activa: activa);

    private async Task AgregarAsync(string codigo, decimal cantidad)
    {
        var producto = await _caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None);
        var resultado = await Venta.AgregarAsync(producto!, cantidad, producto!.UnidadSugeridaId, CancellationToken.None);
        Assert.True(resultado.Exitoso, resultado.Error);
    }

    private async Task<VentaRegistradaDto> CobrarAsync(decimal monto)
    {
        var resultado = await PuntoVenta.CobrarAsync([new DatosPago(MetodoPago.Efectivo, monto, null)], FormatoImpresion.Termica77, CancellationToken.None);
        Assert.True(resultado.Exitoso, resultado.Error);
        return resultado.Valor!;
    }

    [Fact]
    public async Task El_3x2_llega_por_sincronizacion_se_aplica_sin_conexion_y_sale_en_el_ticket()
    {
        var promocion = await TresPorDosAsync();

        await AgregarAsync("BOM-9W", 3);

        var linea = Assert.Single(Venta.Lineas);
        Assert.Equal((300m, 100m, "3x2 Bombillos", 200m), (linea.Importe, linea.DescuentoPromocion, linea.PromocionNombre, linea.Total));
        Assert.Equal((200m, 100m), (Venta.Totales.Total, Venta.Totales.Ahorro));

        await CobrarAsync(200m);

        await using var db = await DbAsync();
        var guardada = await db.Ventas.Include(v => v.Lineas).SingleAsync();
        var guardadaLinea = Assert.Single(guardada.Lineas);
        Assert.Equal((100m, promocion.Id, 0m), (guardadaLinea.DescuentoPromocion, guardadaLinea.PromocionId, guardadaLinea.DescuentoManual));
        Assert.Equal((200m, 100m), (guardada.Total, guardada.AhorroPromociones));

        // Lo que sube al servidor lleva la promoción.
        var pendiente = Assert.Single(await _caja.Obtener<IAlmacenSincronizacion>().ObtenerPendientesAsync(50, CancellationToken.None), o => o.Venta is not null);
        var lineaSync = Assert.Single(pendiente.Venta!.Lineas);
        Assert.Equal((100m, promocion.Id, "3x2 Bombillos"), (lineaSync.DescuentoPromocion, lineaSync.PromocionId, lineaSync.PromocionNombre));

        var ticket = _termica.Tickets.Last().ComoTexto();
        Assert.Contains("Oferta: 3x2 Bombillos", ticket);
        Assert.Contains("Usted ahorró RD$ 100.00", ticket);

        // Reporte local (sin conexión): la promoción, la venta, las unidades, el descuento cedido y lo cobrado.
        var hoy = Comun.Dominio.Comun.HoraDominicana.Fecha(DateTimeOffset.UtcNow);
        var reporte = await _caja.Obtener<IReportesCaja>().GenerarAsync(TipoReporteCaja.Promociones, hoy, hoy, CancellationToken.None);
        Assert.Equal(["3x2 Bombillos", "De línea", 1, 3m, 100m, 200m], Assert.Single(reporte.Secciones[0].Filas));
    }

    [Fact]
    public async Task Al_bajar_la_cantidad_se_deshace_la_oferta_y_al_desactivarla_deja_de_aplicar()
    {
        var id = Guid.CreateVersion7();
        await TresPorDosAsync(id);
        await AgregarAsync("BOM-9W", 3);
        var linea = Assert.Single(Venta.Lineas);

        Assert.True((await Venta.CambiarCantidadAsync(linea.Id, 2, CancellationToken.None)).Exitoso);
        Assert.Equal((0m, null, 200m), (Venta.Lineas[0].DescuentoPromocion, Venta.Lineas[0].PromocionNombre, Venta.Totales.Total));

        Venta.Limpiar();
        await TresPorDosAsync(id, activa: false);   // el panel la desactivó: llega con versión nueva
        await AgregarAsync("BOM-9W", 3);
        Assert.Equal(300m, Venta.Totales.Total);
    }

    [Fact]
    public async Task El_descuento_manual_sobre_una_oferta_pide_supervisor_y_se_calcula_sobre_el_precio_rebajado()
    {
        await TresPorDosAsync();
        await AgregarAsync("BOM-9W", 3);
        var linea = Venta.Lineas[0];

        // D3: un descuento sobre una oferta siempre necesita el PIN, aunque el porcentaje sea bajo.
        Assert.True(PuntoVenta.DescuentoSobrePromocion(linea.Id));
        Assert.False((await PuntoVenta.AplicarDescuentoAsync(linea.Id, 5, null, CancellationToken.None)).Exitoso);
        Assert.True((await PuntoVenta.AplicarDescuentoAsync(linea.Id, 5, PinSupervisor, CancellationToken.None)).Exitoso);

        linea = Venta.Lineas[0];
        Assert.Equal((100m, 10m, 190m), (linea.DescuentoPromocion, linea.DescuentoManual, linea.Total));   // 5% de 200, no de 300

        await CobrarAsync(190m);
        await using var db = await DbAsync();
        var guardada = await db.LineasVenta.SingleAsync();
        Assert.Equal((100m, 10m, 110m, 190m), (guardada.DescuentoPromocion, guardada.DescuentoManual, guardada.Descuento, guardada.Total));
        Assert.Equal("supervisor", guardada.AutorizadoPor);
    }

    [Fact]
    public async Task La_oferta_por_monto_de_factura_se_reparte_entre_las_lineas_y_se_guarda()
    {
        var promocion = await ReplicarAsync(Guid.CreateVersion7(), "5% desde RD$500", TipoPromocion.MontoFactura, [], porcentaje: 5, montoMinimo: 500);

        await AgregarAsync("CLV-3", 10);       // 100
        Assert.Null(Venta.PromocionFacturaNombre);
        await AgregarAsync("MAR-16", 1);       // 500 → 600, 5% = 30

        Assert.Equal(("5% desde RD$500", 570m, 30m), (Venta.PromocionFacturaNombre, Venta.Totales.Total, Venta.Totales.Ahorro));
        Assert.Equal([5m, 25m], Venta.Lineas.Select(l => l.DescuentoFactura));

        await CobrarAsync(570m);
        await using var db = await DbAsync();
        var guardada = await db.Ventas.Include(v => v.Lineas).SingleAsync();
        Assert.Equal((promocion.Id, "5% desde RD$500", 570m), (guardada.PromocionFacturaId, guardada.PromocionFacturaNombre, guardada.Total));
        Assert.Equal(30m, guardada.Lineas.Sum(l => l.DescuentoFactura));
        Assert.Contains("Oferta: 5% desde RD$500", _termica.Tickets.Last().ComoTexto());
    }

    [Fact]
    public async Task La_cotizacion_con_oferta_vencida_puede_respetar_el_precio_cotizado()
    {
        var id = Guid.CreateVersion7();
        await TresPorDosAsync(id);
        await AgregarAsync("BOM-9W", 3);
        var cotizaciones = _caja.Obtener<ICotizacionService>();
        var cotizada = await cotizaciones.CrearDesdeVentaAsync(FormatoImpresion.Termica77, CancellationToken.None);
        Assert.True(cotizada.Exitoso, cotizada.Error);
        Assert.Equal(200m, cotizada.Valor!.Total);

        // Con la oferta vigente, "los precios cambiaron" no salta: hoy se cobraría lo mismo.
        var vigente = (await cotizaciones.BuscarAsync("1", CancellationToken.None)).Valor!;
        Assert.Equal((200m, false), (vigente.TotalActual, vigente.PreciosCambiaron));

        await TresPorDosAsync(id, activa: false);   // la oferta terminó
        var encontrada = (await cotizaciones.BuscarAsync("1", CancellationToken.None)).Valor!;
        Assert.Equal((300m, true), (encontrada.TotalActual, encontrada.PreciosCambiaron));
        Assert.Equal(100m, Assert.Single(encontrada.Lineas).DescuentoPromocion);

        // D8: con el precio cotizado se respeta lo ofrecido; con el de hoy, ya no hay oferta.
        Assert.True((await cotizaciones.CargarEnVentaAsync(encontrada, usarPreciosCotizados: true, CancellationToken.None)).Exitoso);
        Assert.Equal((200m, "3x2 Bombillos"), (Venta.Totales.Total, Venta.Lineas[0].PromocionNombre));
        Assert.Null(Venta.Lineas[0].PromocionId);   // oferta cotizada: no hay promoción vigente detrás
        Assert.True((await cotizaciones.CargarEnVentaAsync(encontrada, usarPreciosCotizados: false, CancellationToken.None)).Exitoso);
        Assert.Equal(300m, Venta.Totales.Total);
    }

    private sealed class TermicaFalsa : IImpresoraTermica
    {
        public List<DocumentoTexto> Tickets { get; } = [];

        public Task ImprimirAsync(string impresora, DocumentoTexto documento, bool abrirGaveta, CancellationToken cancellationToken)
        {
            Tickets.Add(documento);
            return Task.CompletedTask;
        }

        public Task AbrirGavetaAsync(string impresora, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
