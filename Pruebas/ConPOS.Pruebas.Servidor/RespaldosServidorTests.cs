using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Fase 14: respaldos del servidor (pg_dump real), copias de las cajas y bloques de e-NCF para una caja restaurada.</summary>
public sealed class RespaldosServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "conpos-respaldos-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 10), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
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

    private Task<ResumenRespaldosDto> ResumenAsync() => servidor.EjecutarAsync<IRespaldoService, ResumenRespaldosDto>(s => s.ObtenerAsync(CancellationToken.None));

    private async Task<(HttpClient Http, Guid Terminal)> CajaAsync()
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var http = servidor.CreateClient();
        var id = Guid.CreateVersion7();
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-RESPALDO", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        return (http, id);
    }

    [Fact]
    public async Task El_respaldo_de_la_base_es_un_pg_dump_restaurable_copiado_a_la_segunda_carpeta()
    {
        var resumen = await ResumenAsync();
        Assert.NotNull(resumen.PgDump); // este equipo tiene PostgreSQL con sus herramientas

        var archivo = await servidor.EjecutarAsync<IRespaldoService, ArchivoRespaldoDto>(s => s.RespaldarAhoraAsync(CancellationToken.None));

        Assert.Matches(@"^conpos-\d{8}-\d{6}\.dump$", archivo.Archivo);
        Assert.True(archivo.Bytes > 10_000);
        Assert.True(File.Exists(Path.Combine(_carpeta, "copia", archivo.Archivo)));
        Assert.Empty(Directory.GetFiles(Path.Combine(_carpeta, "principal"), "*.parcial"));

        // pg_restore lo lee y trae las tablas de ConPOS.
        var pgRestore = Path.Combine(Path.GetDirectoryName(resumen.PgDump)!, Path.GetFileName(resumen.PgDump).Replace("pg_dump", "pg_restore"));
        using var proceso = Process.Start(new ProcessStartInfo(pgRestore, ["--list", archivo.Ruta]) { RedirectStandardOutput = true, UseShellExecute = false })!;
        var contenido = await proceso.StandardOutput.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        Assert.Equal(0, proceso.ExitCode);
        Assert.Contains("TABLE public ventas", contenido);
        Assert.Contains("TABLE DATA public terminales", contenido);

        resumen = await ResumenAsync();
        Assert.Equal(archivo.Archivo, resumen.Configuracion.UltimoArchivo);
        Assert.Null(resumen.Configuracion.UltimoError);
        Assert.Contains(resumen.Servidor, a => a.Archivo == archivo.Archivo);
        // Ya hubo uno correcto hoy: el automático no lo repite.
        Assert.Null(await servidor.EjecutarAsync<IRespaldoService, ArchivoRespaldoDto?>(s => s.EjecutarSiCorrespondeAsync(CancellationToken.None)));
    }

    [Fact]
    public async Task Los_respaldos_vencidos_se_borran_y_un_fallo_queda_registrado()
    {
        var principal = Path.Combine(_carpeta, "principal");
        Directory.CreateDirectory(principal);
        var viejo = Path.Combine(principal, "conpos-20200101-230000.dump");
        await File.WriteAllTextAsync(viejo, "viejo");
        File.SetLastWriteTimeUtc(viejo, DateTime.UtcNow.AddDays(-40));
        var ajeno = Path.Combine(principal, "otro-archivo.txt");
        await File.WriteAllTextAsync(ajeno, "no se toca");
        File.SetLastWriteTimeUtc(ajeno, DateTime.UtcNow.AddDays(-40));

        await servidor.EjecutarAsync<IRespaldoService, ArchivoRespaldoDto>(s => s.RespaldarAhoraAsync(CancellationToken.None));

        Assert.False(File.Exists(viejo));
        Assert.True(File.Exists(ajeno));

        // Una carpeta inválida (un archivo en su lugar) hace fallar el respaldo: queda el error y se reintenta luego.
        var bloqueada = Path.Combine(_carpeta, "no-es-carpeta");
        await File.WriteAllTextAsync(bloqueada, "x");
        await servidor.EjecutarAsync<IRespaldoService>(s => s.GuardarConfiguracionAsync(
            new GuardarConfiguracionRespaldoDto(true, new TimeOnly(23, 0), bloqueada, null, 30), CancellationToken.None));
        try
        {
            await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IRespaldoService, ArchivoRespaldoDto>(s => s.RespaldarAhoraAsync(CancellationToken.None)));
            Assert.NotNull((await ResumenAsync()).Configuracion.UltimoError);
        }
        finally
        {
            await servidor.EjecutarAsync<IRespaldoService>(s => s.GuardarConfiguracionAsync(
                new GuardarConfiguracionRespaldoDto(true, new TimeOnly(23, 0), principal, Path.Combine(_carpeta, "copia"), 30), CancellationToken.None));
        }
    }

    [Fact]
    public async Task La_caja_sube_su_base_se_conservan_las_ultimas_7_y_el_panel_las_descarga_con_sesion()
    {
        var (http, terminal) = await CajaAsync();
        for (var i = 0; i < 9; i++)
        {
            using var contenido = new ByteArrayContent([1, 2, 3, (byte)i]);
            var respuesta = await http.PostAsync($"{RutasApi.RespaldoTerminal}?nombre=caja.db", contenido);
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        }

        var numero = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None))).Single(t => t.Id == terminal).Numero;
        var deLaCaja = (await ResumenAsync()).Cajas.Where(a => a.NumeroCaja == numero).ToList();
        Assert.Equal(7, deLaCaja.Count);
        Assert.Equal(8, (await File.ReadAllBytesAsync(deLaCaja[0].Ruta))[3]); // la más nueva primero

        // Sin token de caja no se puede subir; el panel exige sesión para descargar.
        var anonimo = servidor.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.PostAsync(RutasApi.RespaldoTerminal, new ByteArrayContent([1]))).StatusCode);
        var url = $"/respaldos/descargar?archivo={Uri.EscapeDataString(deLaCaja[0].Archivo)}";
        Assert.Equal(HttpStatusCode.Redirect, (await anonimo.GetAsync(url)).StatusCode);
        var admin = await servidor.CrearClienteAdminAsync();
        Assert.Equal([1, 2, 3, 8], await admin.GetByteArrayAsync(url));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/respaldos/descargar?archivo=..%5C..%5Cappsettings.json")).StatusCode);
    }

    [Fact]
    public async Task La_caja_recibe_tambien_sus_bloques_agotados_con_el_ultimo_numero_usado()
    {
        await servidor.EjecutarAsync<ISecuenciaService>(s => s.GuardarParametroAsync(
            new GuardarParametroSecuenciaDto(TipoComprobanteFiscal.Consumo, null, true, 5, 1), CancellationToken.None));
        try
        {
            var (http, _) = await CajaAsync();
            var bloque = (await (await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(Guid.CreateVersion7(), 32, 0)))
                .Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>())!.Asignacion!;

            // La caja informa en el latido que llegó al último número: el bloque queda agotado.
            (await http.PostAsJsonAsync(RutasApi.Latido, new LatidoRequest("0.1.0", 0, DateTimeOffset.UtcNow, null,
                [new ConsumoSecuenciaSync(bloque.Id, bloque.Hasta)]))).EnsureSuccessStatusCode();

            var estado = await http.GetFromJsonAsync<SecuenciasCajaResponse>(RutasApi.Secuencias);
            var agotado = Assert.Single(estado!.Asignaciones, a => a.Id == bloque.Id);
            Assert.Equal(bloque.Hasta, agotado.UltimaUsada);
        }
        finally
        {
            await servidor.EjecutarAsync<ISecuenciaService>(s => s.GuardarParametroAsync(
                new GuardarParametroSecuenciaDto(TipoComprobanteFiscal.Consumo, null, true, 500, 100), CancellationToken.None));
        }
    }
}

/// <summary>Fase 14 (pendiente del ADR 0005): dos cajas que se registran a la vez no pasan de los puestos de la licencia.</summary>
public sealed class RegistroConcurrenteTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 1), CancellationToken.None));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Con_un_solo_puesto_libre_de_cinco_registros_simultaneos_entra_uno()
    {
        var sucursal = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<SucursalDto>>(s => s.ListarSucursalesAsync(CancellationToken.None))).First().Id;
        var codigos = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            codigos.Add(await servidor.EjecutarAsync<ITerminalService, string>(async s => (await s.GenerarCodigoRegistroAsync(sucursal, 1, CancellationToken.None)).Codigo));
        }

        var respuestas = await Task.WhenAll(codigos.Select(codigo => servidor.CreateClient()
            .PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(Guid.CreateVersion7(), codigo, "PC", "0.1.0"))));

        Assert.Equal(1, respuestas.Count(r => r.IsSuccessStatusCode));
        Assert.Single(await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None)));
    }
}
