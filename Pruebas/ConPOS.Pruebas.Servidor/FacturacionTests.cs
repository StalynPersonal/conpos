using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Fiscal.Comprobantes;
using ConPOS.Comun.Fiscal.Esquemas;
using ConPOS.Comun.Fiscal.Firma;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Facturación electrónica en el servidor (flujo 3.10) contra PostgreSQL real y una DGII simulada.</summary>
public sealed class FacturacionTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private static readonly EmisorFiscal Emisor = new("101-00000-0", "Ferretería de Pruebas SRL", null, "Principal", "Calle 1", null, null);
    private readonly CertificadosPrueba _certificadoCaja = new("Caja Pruebas");

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 30), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.CreditoFiscal);
        servidor.Dgii.Reiniciar();
        await ConfigurarEnvioAsync(activo: true);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task ConfigurarEnvioAsync(bool activo, AmbienteDgii ambiente = AmbienteDgii.Certificacion) =>
        servidor.EjecutarAsync<IFacturacionService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionFiscalDto(ambiente, servidor.CertificadoServidor.Huella, activo), CancellationToken.None));

    private Task<T> Facturacion<T>(Func<IFacturacionService, Task<T>> accion) => servidor.EjecutarAsync(accion);

    private async Task<(HttpClient Http, Guid TerminalId)> RegistrarCajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-FISCAL", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        return (http, id);
    }

    private static async Task<long> AsignarAsync(HttpClient http, TipoComprobanteFiscal tipo)
    {
        var r = await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), (int)tipo, 0)))
            .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>();
        return r!.Asignacion!.Desde;
    }

    /// <summary>e-CF firmado como lo haría la caja.</summary>
    private ComprobanteSync Firmar(TipoComprobanteFiscal tipo, long secuencia, decimal precio = 118m, EmisorFiscal? emisor = null)
    {
        var cliente = tipo == TipoComprobanteFiscal.Consumo ? ClienteVenta.Consumidor : new ClienteVenta("Constructora Díaz SRL", "131922058");
        var venta = Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, Guid.CreateVersion7(), secuencia, DateTimeOffset.UtcNow,
            Guid.CreateVersion7(), "cajero", cliente, tipo,
            [new DatosLineaVenta(Guid.CreateVersion7(), Guid.CreateVersion7(), "A", "Artículo", Guid.CreateVersion7(), "UND", 1, 1, precio, precio, 0, TasaItbis.General, null, null)],
            [new DatosPago(MetodoPago.Efectivo, precio, null)]);
        venta.AsignarENcf(NumeroENcf.Formatear(tipo, secuencia), DateOnly.FromDateTime(DateTime.Today.AddYears(1)));
        using var certificado = _certificadoCaja.Buscar(_certificadoCaja.Huella)!;
        var e = EmisionComprobante.Emitir(venta, emisor ?? Emisor, certificado, DateTimeOffset.UtcNow);
        return new ComprobanteSync(venta.Id, e.ENcf, (int)tipo, e.EsResumen, e.Xml, e.XmlResumen, e.CodigoSeguridad, e.FechaFirma);
    }

    private static async Task<IReadOnlyList<ResultadoComprobanteSync>> SubirAsync(HttpClient http, params ComprobanteSync[] comprobantes)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarComprobantes, new EnviarComprobantesRequest(comprobantes));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<EnviarComprobantesResponse>())!.Resultados;
    }

    private static async Task<EstadosFiscalesResponse> EstadosAsync(HttpClient http, params string[] encfs) =>
        (await (await http.PostAsJsonAsync(RutasApi.EstadosFiscales, new EstadosFiscalesRequest(encfs))).Content.ReadFromJsonAsync<EstadosFiscalesResponse>())!;

    private async Task<ComprobanteResumenDto> ComprobanteAsync(string encf) =>
        (await Facturacion(s => s.ListarAsync(null, 1000, CancellationToken.None))).Single(c => c.ENcf == encf);

    private Task<ProcesoFiscalDto> ProcesarAsync() => Facturacion(s => s.ProcesarPendientesAsync(CancellationToken.None));

    [Fact]
    public async Task Recibe_lo_que_firmo_la_caja_lo_envia_a_la_dgii_y_la_caja_ve_el_resultado()
    {
        var (http, _) = await RegistrarCajaAsync();
        var e31 = Firmar(TipoComprobanteFiscal.CreditoFiscal, await AsignarAsync(http, TipoComprobanteFiscal.CreditoFiscal));
        var e32 = Firmar(TipoComprobanteFiscal.Consumo, await AsignarAsync(http, TipoComprobanteFiscal.Consumo));

        Assert.All(await SubirAsync(http, e31, e32), r => Assert.Equal(EstadosRecepcionSync.Recibido, r.Estado));
        Assert.All(await SubirAsync(http, e31), r => Assert.Equal(EstadosRecepcionSync.YaRecibido, r.Estado));   // reintento de la caja

        await ProcesarAsync();

        // El E31 va completo y queda en proceso con su TrackId; el E32 menor va como resumen y se acepta en el acto.
        var completo = await ComprobanteAsync(e31.ENcf);
        Assert.Equal((EstadoFiscal.EnProceso, $"TRK-{e31.ENcf}"), (completo.Estado, completo.TrackId));
        Assert.Equal(EstadoFiscal.Aceptado, (await ComprobanteAsync(e32.ENcf)).Estado);
        Assert.Contains(servidor.Dgii.Llamadas, l => l.Operacion == "ECF" && l.Xml == e31.Xml);       // el XML firmado, sin tocar
        Assert.Contains(servidor.Dgii.Llamadas, l => l.Operacion == "RFCE" && l.Xml == e32.XmlResumen);

        // La consulta del TrackId (se fuerza el próximo intento para no esperar).
        await Facturacion(async s => { await s.ReintentarAsync(completo.Id, CancellationToken.None); return true; });
        await ProcesarAsync();
        Assert.Equal(EstadoFiscal.Aceptado, (await ComprobanteAsync(e31.ENcf)).Estado);

        var estados = await EstadosAsync(http, e31.ENcf, e32.ENcf, "E329999999999");
        Assert.Equal((int)AmbienteDgii.Certificacion, estados.Ambiente);
        Assert.Equal(2, estados.Estados.Count);
        Assert.All(estados.Estados, e => Assert.Equal((int)EstadoFiscal.Aceptado, e.Estado));
    }

    [Fact]
    public async Task Rechaza_un_xml_alterado_un_e_ncf_ajeno_o_de_otra_empresa()
    {
        var (http, _) = await RegistrarCajaAsync();
        var (otra, _) = await RegistrarCajaAsync();
        var mio = await AsignarAsync(http, TipoComprobanteFiscal.CreditoFiscal);
        var ajeno = await AsignarAsync(otra, TipoComprobanteFiscal.CreditoFiscal);

        var valido = Firmar(TipoComprobanteFiscal.CreditoFiscal, mio);
        var alterado = valido with { Xml = valido.Xml.Replace("<MontoTotal>118.00</MontoTotal>", "<MontoTotal>18.00</MontoTotal>") };
        var deOtraCaja = Firmar(TipoComprobanteFiscal.CreditoFiscal, ajeno);
        var otraEmpresa = Firmar(TipoComprobanteFiscal.CreditoFiscal, mio + 1, emisor: Emisor with { Rnc = "130000001" });

        var resultados = await SubirAsync(http, alterado, deOtraCaja, otraEmpresa);

        Assert.All(resultados, r => Assert.Equal(EstadosRecepcionSync.Rechazado, r.Estado));
        Assert.Contains("firma", resultados[0].Error);
        Assert.Contains("no pertenece", resultados[1].Error);
        Assert.Contains("RNC del emisor", resultados[2].Error);

        // El original, sin alterar, sí entra.
        Assert.Equal(EstadosRecepcionSync.Recibido, Assert.Single(await SubirAsync(http, valido)).Estado);
    }

    [Fact]
    public async Task Sin_internet_reintenta_con_espera_y_un_rechazo_de_la_dgii_es_definitivo()
    {
        var (http, _) = await RegistrarCajaAsync();
        var c = Firmar(TipoComprobanteFiscal.CreditoFiscal, await AsignarAsync(http, TipoComprobanteFiscal.CreditoFiscal));
        await SubirAsync(http, c);

        servidor.Dgii.SinRed = true;
        await ProcesarAsync();
        var sinRed = await ComprobanteAsync(c.ENcf);
        Assert.Equal(EstadoFiscal.ErrorComunicacion, sinRed.Estado);
        Assert.Equal(1, sinRed.Intentos);
        Assert.True(sinRed.ProximoIntento > DateTimeOffset.UtcNow);
        Assert.Contains("Sin internet", sinRed.Mensajes);

        // Mientras no llega la hora del próximo intento, no se vuelve a llamar a la DGII.
        var llamadas = servidor.Dgii.Llamadas.Count;
        await ProcesarAsync();
        Assert.Equal(llamadas, servidor.Dgii.Llamadas.Count);

        servidor.Dgii.SinRed = false;
        servidor.Dgii.Consulta = _ => new RespuestaDgii(true, EstadoFiscal.Rechazado, null, "2: El RNC del comprador no está activo.");
        await Facturacion(async s => { await s.ReintentarAsync(sinRed.Id, CancellationToken.None); return true; });
        await ProcesarAsync();                                    // se envía: TrackId
        await Facturacion(async s => { await s.ReintentarAsync(sinRed.Id, CancellationToken.None); return true; });
        await ProcesarAsync();                                    // se consulta: rechazado

        var rechazado = await ComprobanteAsync(c.ENcf);
        Assert.Equal(EstadoFiscal.Rechazado, rechazado.Estado);
        Assert.Contains("no está activo", rechazado.Mensajes);
        await Assert.ThrowsAsync<DominioException>(() => Facturacion(async s => { await s.ReintentarAsync(rechazado.Id, CancellationToken.None); return true; }));
        Assert.Contains((await Facturacion(s => s.ResumirAsync(CancellationToken.None))).Alertas, a => a.Mensaje.Contains("rechazado"));
    }

    [Fact]
    public async Task Con_el_envio_apagado_se_recibe_pero_no_se_envia()
    {
        await ConfigurarEnvioAsync(activo: false);
        var (http, _) = await RegistrarCajaAsync();
        var c = Firmar(TipoComprobanteFiscal.CreditoFiscal, await AsignarAsync(http, TipoComprobanteFiscal.CreditoFiscal));
        await SubirAsync(http, c);

        var proceso = await ProcesarAsync();

        Assert.Equal(new ProcesoFiscalDto(0, 0, 0), proceso);
        Assert.DoesNotContain(servidor.Dgii.Llamadas, l => l.ENcf == c.ENcf);
        Assert.Equal(EstadoFiscal.PendienteEnvio, (await ComprobanteAsync(c.ENcf)).Estado);
        Assert.Contains((await Facturacion(s => s.ResumirAsync(CancellationToken.None))).Alertas, a => a.Mensaje.Contains("está apagado"));

        // Activar el envío exige el certificado del servidor.
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IFacturacionService>(s =>
            s.GuardarConfiguracionAsync(new GuardarConfiguracionFiscalDto(AmbienteDgii.Pruebas, null, true), CancellationToken.None)));
    }

    [Fact]
    public async Task Los_numeros_libres_se_anulan_ante_la_dgii_con_un_anecf_firmado_por_el_servidor()
    {
        var (http, terminalId) = await RegistrarCajaAsync();
        await AsignarAsync(http, TipoComprobanteFiscal.Consumo);
        await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(terminalId, CancellationToken.None));
        var asignacion = (await servidor.EjecutarAsync<ISecuenciaService, IReadOnlyList<AsignacionDto>>(s => s.ListarAsignacionesAsync(CancellationToken.None)))
            .Single(a => a.TerminalId == terminalId);
        await servidor.EjecutarAsync<ISecuenciaService, AsignacionDto>(s => s.ConciliarAsync(asignacion.Id, CancellationToken.None));

        await Facturacion(s => s.AnularLibresDeAsignacionAsync(asignacion.Id, CancellationToken.None));
        await Assert.ThrowsAsync<DominioException>(() => Facturacion(s => s.AnularLibresDeAsignacionAsync(asignacion.Id, CancellationToken.None)));
        await ProcesarAsync();

        var anulacion = (await Facturacion(s => s.ListarAnulacionesAsync(CancellationToken.None))).Single(a => a.Desde == asignacion.Desde);
        Assert.Equal(EstadoAnulacion.Aceptada, anulacion.Estado);
        Assert.Equal(500, anulacion.Cantidad);

        var anecf = servidor.Dgii.Llamadas.Last(l => l.Operacion == "ANECF").Xml;
        Assert.Empty(ValidadorEsquemas.Validar(anecf, ValidadorEsquemas.Anecf));
        Assert.True(FirmadorXml.Verificar(anecf, out var firmante));
        Assert.Equal(servidor.CertificadoServidor.Huella, firmante!.Thumbprint);
        Assert.Contains(NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, asignacion.Desde), anecf);

        // Lo no asignado de un rango también se puede retirar del pool y anular.
        var rango = await servidor.EjecutarAsync<ISecuenciaService, Guid>(s => s.RegistrarRangoAsync(
            new RegistrarRangoDto(TipoComprobanteFiscal.NotaDebito, 1, 40, DateOnly.FromDateTime(DateTime.Today.AddMonths(1))), CancellationToken.None));
        await Facturacion(s => s.AnularNoAsignadosDeRangoAsync(rango, CancellationToken.None));
        var retirado = (await servidor.EjecutarAsync<ISecuenciaService, IReadOnlyList<RangoDto>>(s => s.ListarRangosAsync(CancellationToken.None))).Single(r => r.Id == rango);
        Assert.Equal(0, retirado.Disponibles);
    }
}
