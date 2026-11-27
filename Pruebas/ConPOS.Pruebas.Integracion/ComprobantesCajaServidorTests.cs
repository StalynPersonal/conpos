using System.Text;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Fiscal.Esquemas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Comprobantes nuevos: nota de débito (E33) emitida por el servidor y cobrada en la caja, notas de crédito y débito de los
/// suplidores (con devolución de mercancía) y envío de la factura en PDF por correo.
/// </summary>
public sealed class ComprobantesCajaServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 5), CancellationToken.None));
        foreach (var tipo in new[] { TipoComprobanteFiscal.Consumo, TipoComprobanteFiscal.CreditoFiscal, TipoComprobanteFiscal.NotaDebito })
        {
            await servidor.AsegurarRangoAsync(tipo);
        }

        await servidor.EjecutarAsync<IFacturacionService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionFiscalDto(AmbienteDgii.Pruebas, servidor.CertificadoServidor.Huella, true), CancellationToken.None));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task<(Guid Id, string Numero, string? ENcf)> VenderAsync(CajaConectada caja, string codigo, decimal cantidad, decimal total,
        ClienteCajaDto? cliente = null)
    {
        var venta = caja.Obtener<IVentaEnCurso>();
        if (cliente is not null)
        {
            await venta.EstablecerClienteRegistradoAsync(cliente, cliente.TipoComprobante, CancellationToken.None);
        }

        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
        Assert.True((await venta.AgregarAsync(producto, cantidad, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
        var r = await caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, total, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(r.Exitoso, r.Error);
        var resumen = (await caja.Obtener<IPosLocal>().ObtenerVentaAsync(r.Valor!.Id, CancellationToken.None))!;
        return (resumen.Id, resumen.NumeroTexto, resumen.ENcf);
    }

    [Fact]
    public async Task La_nota_de_debito_E33_se_emite_sobre_la_venta_y_se_cobra_en_la_caja()
    {
        await Entorno.ProductoAsync("ND-PROD", precio: 118m, cantidad: 20);
        var cliente = await servidor.EjecutarAsync<IClienteService, Guid>(s => s.CrearAsync(new GuardarClienteDto(
            "Constructora Débito SRL", "131000079", null, null, null, TipoComprobanteFiscal.CreditoFiscal, null, true, true, 10_000m, 30), CancellationToken.None));
        await using var caja = await Entorno.CajaListaParaVenderAsync();
        var registrado = (await caja.Obtener<IClientesLocales>().ObtenerAsync(cliente, CancellationToken.None))!;
        var conCliente = await VenderAsync(caja, "ND-PROD", 1, 118m, registrado);
        var sinCliente = await VenderAsync(caja, "ND-PROD", 1, 118m);
        Assert.True((await caja.SincronizarAsync()).Exitosa);

        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<INotaDebitoService, NotaDebitoDto>(s => s.EmitirAsync(
            new EmitirNotaDebitoDto(sinCliente.ENcf!, "Flete", 236m, TasaItbis.General, "Entrega a domicilio"), CancellationToken.None)));
        var nota = await servidor.EjecutarAsync<INotaDebitoService, NotaDebitoDto>(s => s.EmitirAsync(
            new EmitirNotaDebitoDto(conCliente.ENcf!, "Flete de entrega", 236m, TasaItbis.General, "Entrega a la obra"), CancellationToken.None));
        Assert.StartsWith("E33", nota.ENcf);
        Assert.Equal(("ND-000001", conCliente.ENcf), (nota.Numero, nota.ENcfOriginal));

        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            var comprobante = await db.ComprobantesFiscales.SingleAsync(c => c.ENcf == nota.ENcf);
            Assert.Equal(TipoComprobanteFiscal.NotaDebito, comprobante.Tipo);
            Assert.Empty(ValidadorEsquemas.Validar(comprobante.Xml, ValidadorEsquemas.EsquemaEcf(33)));
            Assert.Contains($"<NCFModificado>{conCliente.ENcf}</NCFModificado>", comprobante.Xml);
        }

        Assert.Equal(236m, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Saldo);

        // La caja la recibe como una factura pendiente y la cobra con un abono.
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        var cuenta = Assert.Single(await caja.Obtener<IClientesLocales>().CuentasPendientesAsync(cliente, CancellationToken.None));
        Assert.Equal(("ND-000001", 236m, nota.ENcf), (cuenta.NumeroVenta, cuenta.Saldo, cuenta.ENcf));
        Assert.True((await caja.Obtener<ICobrosService>().RegistrarAbonoAsync(cliente, 236m, MetodoPago.Efectivo, null, FormatoImpresion.NoImprimir, CancellationToken.None)).Exitoso);
        Assert.True((await caja.SincronizarAsync()).Exitosa);
        Assert.Equal(0m, (await servidor.EjecutarAsync<IClienteService, ClienteDto?>(s => s.ObtenerAsync(cliente, CancellationToken.None)))!.Saldo);

        // En el 607, a crédito y con el e-NCF que modifica.
        var hoy = DateTime.Today;
        var archivo = await servidor.EjecutarAsync<IReportesService, ArchivoDto>(s => s.Generar607Async(hoy.Year, hoy.Month, CancellationToken.None));
        var linea = Encoding.ASCII.GetString(archivo.Contenido).Split('\n').Single(l => l.Contains(nota.ENcf!));
        Assert.Contains(conCliente.ENcf!, linea);
        Assert.Contains("200.00", linea);   // 236 con ITBIS = 200 + 36
    }

    [Fact]
    public async Task Las_notas_del_suplidor_rebajan_o_suben_la_deuda_y_la_devolucion_saca_la_mercancia()
    {
        var (producto, almacen) = await Entorno.ProductoAsync("NS-PROD", precio: 200m, cantidad: 1);
        var suplidor = await servidor.EjecutarAsync<IComprasService, Guid>(s => s.CrearSuplidorAsync(
            new GuardarSuplidorDto("Distribuidora Notas SRL", "101777666", null, null, null, 30, false, true), CancellationToken.None));
        await servidor.EjecutarAsync<IComprasService, RecepcionDto>(s => s.RegistrarRecepcionAsync(new RegistrarRecepcionDto(
            suplidor, null, almacen, ComprobanteCompra.DelSuplidor, "B0100000555", DateOnly.FromDateTime(DateTime.Today), CondicionPago.Credito, null,
            TiposBienServicio.CostoDeVenta, 0, false, null, [new LineaRecepcionDto(producto, 10, 100m)]), CancellationToken.None));
        Assert.Equal(11m, await Entorno.ExistenciaServidorAsync(producto, almacen));

        Task<NotaSuplidorDto> Registrar(TipoNotaSuplidor tipo, string ncf, decimal subtotal, decimal itbis, params DatosLineaDevolucionCompra[] lineas) =>
            servidor.EjecutarAsync<IFinanzasService, NotaSuplidorDto>(s => s.RegistrarNotaSuplidorAsync(new RegistrarNotaSuplidorDto(
                suplidor, tipo, ncf, "B0100000555", DateOnly.FromDateTime(DateTime.Today), TiposBienServicio.CostoDeVenta, subtotal, itbis, "Prueba",
                lineas.Length > 0 ? almacen : null, lineas), CancellationToken.None));

        // Nota de crédito por 2 unidades devueltas (200 + 36 de ITBIS): baja la deuda y la existencia.
        var credito = await Registrar(TipoNotaSuplidor.NotaCredito, "B0400000001", 0, 36m, new DatosLineaDevolucionCompra(producto, 2, 100m));
        Assert.Equal((236m, 1), (credito.Total, credito.LineasDevueltas));
        Assert.Equal(9m, await Entorno.ExistenciaServidorAsync(producto, almacen));
        var deuda = await servidor.EjecutarAsync<IFinanzasService, ResumenCuentasPagarDto>(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None));
        Assert.Equal(944m, deuda.Total);   // 1,180 - 236

        await Assert.ThrowsAsync<DominioException>(() => Registrar(TipoNotaSuplidor.NotaCredito, "B0400000001", 10m, 0));   // NCF repetido
        await Assert.ThrowsAsync<DominioException>(() => Registrar(TipoNotaSuplidor.NotaCredito, "B0400000002", 5000m, 0));   // más que la deuda

        // Nota de débito: una cuenta por pagar más.
        await Registrar(TipoNotaSuplidor.NotaDebito, "B0300000001", 50m, 9m);
        deuda = await servidor.EjecutarAsync<IFinanzasService, ResumenCuentasPagarDto>(s => s.ResumirCuentasPagarAsync(suplidor, CancellationToken.None));
        Assert.Equal(1003m, deuda.Total);
        Assert.Contains(deuda.Pendientes, c => c.Documento == "B0300000001" && c.Origen == OrigenCuentaPorPagar.NotaDebito);

        // Las dos van al 606 con la factura que modifican.
        var hoy = DateTime.Today;
        var archivo = Encoding.ASCII.GetString((await servidor.EjecutarAsync<IReportesService, ArchivoDto>(s => s.Generar606Async(hoy.Year, hoy.Month, CancellationToken.None))).Contenido);
        Assert.Contains(archivo.Split('\n'), l => l.Contains("B0400000001") && l.Contains("B0100000555"));
        Assert.Contains(archivo.Split('\n'), l => l.Contains("B0300000001") && l.Contains("B0100000555"));
    }

    [Fact]
    public async Task La_caja_envia_la_factura_en_PDF_por_correo_con_el_servidor_de_correo_del_panel()
    {
        await Entorno.ProductoAsync("MAIL-01", precio: 100m, cantidad: 10);
        await using var caja = await Entorno.CajaListaParaVenderAsync(configurar: s => CajaPruebas.Reemplazar<IImpresoraPaginas>(s, new PdfFalso()));
        var venta = await VenderAsync(caja, "MAIL-01", 1, 100m);
        var correo = caja.Obtener<ICorreoCaja>();

        // Sin configurar, el servidor lo dice.
        var sinConfigurar = await correo.EnviarVentaAsync(venta.Id, "cliente@ejemplo.com", CancellationToken.None);
        Assert.False(sinConfigurar.Exitoso);
        Assert.Contains("no está configurado", sinConfigurar.Error);

        var guardada = await servidor.EjecutarAsync<ICorreoService, ConfiguracionCorreoDto>(s => s.GuardarAsync(new GuardarConfiguracionCorreoDto(
            "smtp.ejemplo.com", 587, true, "facturas@ferreteria.com", "ClaveSecreta1", "facturas@ferreteria.com", "Ferretería de Pruebas"), CancellationToken.None));
        Assert.True(guardada is { Configurada: true, TieneContrasena: true });
        await using (var alcance = servidor.Services.CreateAsyncScope())
        {
            var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
            Assert.DoesNotContain("ClaveSecreta1", (await db.ConfiguracionesCorreo.SingleAsync()).ContrasenaProtegida);
        }

        Assert.False((await correo.EnviarVentaAsync(venta.Id, "no-es-correo", CancellationToken.None)).Exitoso);
        var enviado = await correo.EnviarVentaAsync(venta.Id, "cliente@ejemplo.com", CancellationToken.None);
        Assert.True(enviado.Exitoso, enviado.Error);

        var (smtp, mensaje) = servidor.Correos.Enviados.Last();
        Assert.Equal(("smtp.ejemplo.com", "ClaveSecreta1", "cliente@ejemplo.com"), (smtp.Servidor, smtp.Contrasena, mensaje.Destino));
        Assert.Equal($"Factura {venta.ENcf}.pdf", mensaje.Adjunto!.Nombre);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(mensaje.Adjunto.Contenido));

        // Sin conexión no se puede.
        caja.Red.Caido = true;
        Assert.False((await correo.EnviarVentaAsync(venta.Id, "cliente@ejemplo.com", CancellationToken.None)).Exitoso);
    }

    /// <summary>Genera un PDF mínimo en la ruta pedida (la caja de pruebas no tiene GDI+).</summary>
    private sealed class PdfFalso : IImpresoraPaginas
    {
        public IReadOnlyList<string> ImpresorasInstaladas() => [];

        public Task ImprimirAsync(ContenidoPagina contenido, string? impresora, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task GuardarPdfAsync(ContenidoPagina contenido, string ruta, CancellationToken cancellationToken) =>
            File.WriteAllTextAsync(ruta, "%PDF-1.4\n% factura de prueba\n%%EOF", cancellationToken);
    }
}
