using System.IO.Compression;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Fiscal.Comprobantes;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Archivo de conservación de e-CF: exportación a .zip por rango y copia automática a disco (sin repetir).</summary>
public sealed class ArchivoFiscalServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private static readonly EmisorFiscal Emisor = new("101-00000-0", "Ferretería de Pruebas SRL", null, "Principal", "Calle 1", null, null);
    private readonly CertificadosPrueba _certificadoCaja = new("Caja Archivo");
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "conpos-archivo-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 10), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        servidor.Dgii.Reiniciar();
        await servidor.EjecutarAsync<IFacturacionService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionFiscalDto(AmbienteDgii.Certificacion, servidor.CertificadoServidor.Huella, true), CancellationToken.None));
        await servidor.EjecutarAsync<IRespaldoService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionRespaldoDto(true, new TimeOnly(23, 0), Path.Combine(_carpeta, "principal"), Path.Combine(_carpeta, "copia"), 30),
            CancellationToken.None));
    }

    public Task DisposeAsync()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }

        return Task.CompletedTask;
    }

    [Fact]
    public async Task Exporta_a_zip_y_archiva_a_disco_los_aceptados_sin_repetir()
    {
        var http = await RegistrarCajaAsync();
        var a = Firmar(await AsignarAsync(http));
        var b = Firmar(await AsignarAsync(http));
        await SubirAsync(http, a, b);
        await servidor.EjecutarAsync<IFacturacionService, ProcesoFiscalDto>(s => s.ProcesarPendientesAsync(CancellationToken.None));

        // Las dos E32 (consumo, van como resumen) quedan Aceptadas.
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var zip = await servidor.EjecutarAsync<IArchivoFiscalService, byte[]>(s => s.ExportarZipAsync(hoy.AddDays(-1), hoy.AddDays(1), CancellationToken.None));
        using (var paquete = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
        {
            var nombres = paquete.Entries.Select(e => e.FullName).ToList();
            Assert.Contains(nombres, n => n.EndsWith($"{a.ENcf}.xml"));
            Assert.Contains(nombres, n => n.EndsWith($"{b.ENcf}.xml"));
            var indice = paquete.Entries.Single(e => e.FullName.Contains("_indice-") && e.FullName.EndsWith(".csv"));
            using var lector = new StreamReader(indice.Open());
            Assert.Contains(a.ENcf, await lector.ReadToEndAsync());
        }

        // Copia automática a disco (carpeta principal y secundaria).
        Assert.Equal(2, await servidor.EjecutarAsync<IArchivoFiscalService, int>(s => s.ArchivarNuevosAsync(CancellationToken.None)));
        var principal = Path.Combine(_carpeta, "principal", "archivo-ecf");
        var archivoA = Directory.GetFiles(principal, $"{a.ENcf}.xml", SearchOption.AllDirectories).Single();
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_carpeta, "copia", "archivo-ecf"), $"{b.ENcf}.xml", SearchOption.AllDirectories));
        Assert.NotEmpty(Directory.GetFiles(principal, "_indice-*.csv", SearchOption.AllDirectories));

        // No se vuelve a copiar lo ya archivado (quedó marcado).
        var escrito = File.GetLastWriteTimeUtc(archivoA);
        Assert.Equal(0, await servidor.EjecutarAsync<IArchivoFiscalService, int>(s => s.ArchivarNuevosAsync(CancellationToken.None)));
        Assert.Equal(escrito, File.GetLastWriteTimeUtc(archivoA));
    }

    private async Task<HttpClient> RegistrarCajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-ARCHIVO", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        return http;
    }

    private static async Task<long> AsignarAsync(HttpClient http)
    {
        var r = await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), (int)TipoComprobanteFiscal.Consumo, 0)))
            .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>();
        return r!.Asignacion!.Desde;
    }

    private ComprobanteSync Firmar(long secuencia)
    {
        var venta = Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, Guid.CreateVersion7(), secuencia, DateTimeOffset.UtcNow,
            Guid.CreateVersion7(), "cajero", ClienteVenta.Consumidor, TipoComprobanteFiscal.Consumo,
            [new DatosLineaVenta(Guid.CreateVersion7(), Guid.CreateVersion7(), "A", "Artículo", Guid.CreateVersion7(), "UND", 1, 1, 118m, 118m, 0, TasaItbis.General, null, null)],
            [new DatosPago(MetodoPago.Efectivo, 118m, null)]);
        venta.AsignarENcf(NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, secuencia), DateOnly.FromDateTime(DateTime.Today.AddYears(1)));
        using var certificado = _certificadoCaja.Buscar(_certificadoCaja.Huella)!;
        var e = EmisionComprobante.Emitir(venta, Emisor, certificado, DateTimeOffset.UtcNow);
        return new ComprobanteSync(venta.Id, e.ENcf, (int)TipoComprobanteFiscal.Consumo, e.EsResumen, e.Xml, e.XmlResumen, e.CodigoSeguridad, e.FechaFirma);
    }

    private static async Task SubirAsync(HttpClient http, params ComprobanteSync[] comprobantes)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarComprobantes, new EnviarComprobantesRequest(comprobantes));
        respuesta.EnsureSuccessStatusCode();
    }
}
