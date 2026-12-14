using System.Net.Http.Headers;
using System.Net.Http.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Sincronizacion;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Asignación de secuencia e-NCF (flujo 3.12) contra PostgreSQL real.</summary>
public sealed class SecuenciasTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private static readonly DateOnly Vence = DateOnly.FromDateTime(DateTime.Today.AddYears(1));
    private Guid _und, _detalle;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 30), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
        _und = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None)))
            .Single(u => u.Codigo == "UND").Id;
        _detalle = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None)))
            .Single(l => l.EsPredeterminada).Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<T> ConServicioAsync<T>(Func<ISecuenciaService, Task<T>> accion) => servidor.EjecutarAsync(accion);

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
        var registro = await (await http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(id, codigo, "PC-SECUENCIAS", "0.1.0")))
            .Content.ReadFromJsonAsync<RegistrarTerminalResponse>();
        var token = await (await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(id, registro!.Secreto, "0.1.0")))
            .Content.ReadFromJsonAsync<TokenTerminalResponse>();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        return (http, id);
    }

    private static async Task<SolicitarSecuenciaResponse> SolicitarAsync(HttpClient http, TipoComprobanteFiscal tipo, long restantes = 0, Guid? solicitud = null)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.SolicitarSecuencia, new SolicitarSecuenciaRequest(solicitud ?? Guid.CreateVersion7(), (int)tipo, restantes));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<SolicitarSecuenciaResponse>())!;
    }

    private static async Task<IReadOnlyList<ResultadoOperacionSync>> EnviarAsync(HttpClient http, params OperacionSyncRequest[] operaciones)
    {
        var respuesta = await http.PostAsJsonAsync(RutasApi.EnviarOperaciones, new EnviarOperacionesRequest(operaciones));
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<EnviarOperacionesResponse>())!.Resultados;
    }

    private async Task<Guid> CrearProductoAsync(string codigo)
    {
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        return await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, _und, TasaItbis.General, 0, [], [new PrecioDto(_detalle, 0, 100m, null)]),
            CancellationToken.None));
    }

    private static OperacionSyncRequest AbrirTurno(Guid turnoId, long secuencia) => new(
        Guid.CreateVersion7(), secuencia, TiposOperacion.TurnoAbierto, DateTimeOffset.UtcNow,
        Turno: new TurnoSync(turnoId, Guid.CreateVersion7(), "cajero", "Cajero", 0m, DateTimeOffset.UtcNow.AddHours(-1), false,
            null, null, null, null, [], []));

    private OperacionSyncRequest Vender(Guid turnoId, Guid productoId, long secuencia, long numero, string? encf, int tipo = 32, string? documento = null) => new(
        Guid.CreateVersion7(), secuencia, TiposOperacion.Venta, DateTimeOffset.UtcNow,
        Venta: new VentaSync(Guid.CreateVersion7(), turnoId, numero, DateTimeOffset.UtcNow, Guid.CreateVersion7(), "cajero",
            documento is null ? "Consumidor final" : "Cliente", documento, tipo,
            [new LineaVentaSync(Guid.CreateVersion7(), productoId, "COD", "Producto", _und, "UND", 1, 1, 100m, 100m, 0, 18, null, null)],
            [new PagoVentaSync(1, 100m, null)], 100m, encf));

    private async Task<AsignacionDto> AsignacionAsync(Guid id) =>
        (await ConServicioAsync(s => s.ListarAsignacionesAsync(CancellationToken.None))).Single(a => a.Id == id);

    [Fact]
    public async Task Cajas_que_piden_a_la_vez_reciben_bloques_exclusivos()
    {
        var cajas = new[] { await RegistrarCajaAsync(), await RegistrarCajaAsync(), await RegistrarCajaAsync() };

        // 12 solicitudes simultáneas (4 por caja) contra el mismo pool de E32.
        var respuestas = await Task.WhenAll(cajas.SelectMany(c => Enumerable.Range(0, 4).Select(_ => SolicitarAsync(c.Http, TipoComprobanteFiscal.Consumo))));

        var bloques = respuestas.Select(r => Assert.IsType<AsignacionSecuenciaSync>(r.Asignacion)).OrderBy(a => a.Desde).ToList();
        Assert.Equal(12, bloques.Count);
        Assert.All(bloques, b => Assert.Equal(500, b.Hasta - b.Desde + 1));
        for (var i = 1; i < bloques.Count; i++)
        {
            Assert.Equal(bloques[i - 1].Hasta + 1, bloques[i].Desde);   // contiguos y sin solaparse
        }

        // Cada caja ve solo sus bloques.
        var deLaPrimera = await cajas[0].Http.GetFromJsonAsync<SecuenciasCajaResponse>(RutasApi.Secuencias);
        Assert.Equal(4, deLaPrimera!.Asignaciones.Count);
        Assert.Contains(deLaPrimera.Parametros, p => p is { Tipo: 32, Habilitado: true, Cantidad: 500, Umbral: 100 });
        Assert.Contains(deLaPrimera.Parametros, p => p is { Tipo: 45, Habilitado: false });
    }

    [Fact]
    public async Task Repetir_la_solicitud_devuelve_la_misma_asignacion()
    {
        var (http, _) = await RegistrarCajaAsync();
        var solicitud = Guid.CreateVersion7();

        var primera = await SolicitarAsync(http, TipoComprobanteFiscal.Consumo, solicitud: solicitud);
        var repetida = await SolicitarAsync(http, TipoComprobanteFiscal.Consumo, solicitud: solicitud);

        Assert.Equal(primera.Asignacion, repetida.Asignacion);

        // Con más restantes que el umbral no se asigna otra (la caja no acapara números).
        var sobrada = await SolicitarAsync(http, TipoComprobanteFiscal.Consumo, restantes: 450);
        Assert.Null(sobrada.Asignacion);
        Assert.Contains("todavía tiene 450", sobrada.Error);
    }

    [Fact]
    public async Task Asignar_a_mano_exige_rango_vigente_y_consume_del_pool_hasta_agotarlo()
    {
        var (_, terminalId) = await RegistrarCajaAsync();

        // Sin un rango del tipo no se puede asignar un tramo a la caja.
        var sinRango = await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(s =>
            s.GuardarComprobanteDeCajaAsync(new GuardarComprobanteCajaDto(terminalId, TipoComprobanteFiscal.Gubernamental, 1, 50), CancellationToken.None)));
        Assert.Contains("no cabe en ningún rango", sinRango.Message);

        await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.Gubernamental, 1, 60, Vence), CancellationToken.None));

        // Asigna a mano 1–50 a la caja: quedan 10 números sin asignar en el rango.
        var comprobante = await ConServicioAsync(s => s.GuardarComprobanteDeCajaAsync(
            new GuardarComprobanteCajaDto(terminalId, TipoComprobanteFiscal.Gubernamental, 1, 50), CancellationToken.None));
        Assert.NotNull(comprobante.Bloque);
        Assert.Equal((1L, 50L), (comprobante.Bloque!.Desde, comprobante.Bloque.Hasta));
        Assert.Equal(10, Assert.Single(await ConServicioAsync(s => s.ListarRangosAsync(CancellationToken.None)),
            r => r.Tipo == TipoComprobanteFiscal.Gubernamental).Disponibles);

        // Ampliar el mismo tramo a 1–60 consume el resto del rango: queda agotado.
        await ConServicioAsync(s => s.GuardarComprobanteDeCajaAsync(
            new GuardarComprobanteCajaDto(terminalId, TipoComprobanteFiscal.Gubernamental, 1, 60), CancellationToken.None));
        var rango = Assert.Single(await ConServicioAsync(s => s.ListarRangosAsync(CancellationToken.None)), r => r.Tipo == TipoComprobanteFiscal.Gubernamental);
        Assert.Equal("Agotado", rango.Estado);
        Assert.Equal(0, rango.Disponibles);

        // No se puede eliminar un rango del que ya se asignó; uno sin asignar sí.
        await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(async s => { await s.EliminarRangoAsync(rango.Id, CancellationToken.None); return true; }));
        var otro = await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.Gubernamental, 61, 80, Vence), CancellationToken.None));
        await ConServicioAsync(async s => { await s.EliminarRangoAsync(otro, CancellationToken.None); return true; });

        // Corregir un rango mal digitado: no puede dejar fuera lo ya asignado a la caja (1–60)...
        var corto = await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(async s =>
        {
            await s.EditarRangoAsync(new EditarRangoDto(rango.Id, 1, 40, Vence), CancellationToken.None);
            return true;
        }));
        Assert.Contains("debe cubrirlos", corto.Message);

        // ...ni solaparse con otro rango del tipo; ampliarlo sí, y lo nuevo queda disponible.
        var vecino = await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.Gubernamental, 200, 300, Vence), CancellationToken.None));
        await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(async s =>
        {
            await s.EditarRangoAsync(new EditarRangoDto(rango.Id, 1, 250, Vence), CancellationToken.None);
            return true;
        }));
        await ConServicioAsync(async s => { await s.EditarRangoAsync(new EditarRangoDto(rango.Id, 1, 100, Vence.AddMonths(1)), CancellationToken.None); return true; });
        var corregido = Assert.Single(await ConServicioAsync(s => s.ListarRangosAsync(CancellationToken.None)), r => r.Id == rango.Id);
        Assert.Equal((1L, 100L, 40L, "Vigente"), (corregido.Desde, corregido.Hasta, corregido.Disponibles, corregido.Estado));
        Assert.Equal(Vence.AddMonths(1), corregido.Vencimiento);
        await ConServicioAsync(async s => { await s.EliminarRangoAsync(vecino, CancellationToken.None); return true; });
    }

    [Fact]
    public async Task Los_rangos_de_un_tipo_no_se_solapan()
    {
        await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.NotaDebito, 100, 200, Vence), CancellationToken.None));

        var error = await Assert.ThrowsAsync<DominioException>(() =>
            ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.NotaDebito, 150, 300, Vence), CancellationToken.None)));
        Assert.Contains("se solapa", error.Message);

        // Otro tipo con los mismos números sí (son pools distintos).
        await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.GastosMenores, 150, 300, Vence), CancellationToken.None));
    }

    [Fact]
    public async Task No_se_asignan_a_mano_tramos_que_se_solapen_entre_cajas()
    {
        await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.RegimenesEspeciales, 1, 1000, Vence), CancellationToken.None));
        var (_, terminalA) = await RegistrarCajaAsync();
        var (_, terminalB) = await RegistrarCajaAsync();

        await ConServicioAsync(s => s.GuardarComprobanteDeCajaAsync(
            new GuardarComprobanteCajaDto(terminalA, TipoComprobanteFiscal.RegimenesEspeciales, 1, 20), CancellationToken.None));

        // La caja B no puede tomar números que ya tiene A.
        var choque = await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(s =>
            s.GuardarComprobanteDeCajaAsync(new GuardarComprobanteCajaDto(terminalB, TipoComprobanteFiscal.RegimenesEspeciales, 15, 40), CancellationToken.None)));
        Assert.Contains("se solapa", choque.Message);

        // Un tramo fuera de todo rango autorizado tampoco se admite.
        var fuera = await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(s =>
            s.GuardarComprobanteDeCajaAsync(new GuardarComprobanteCajaDto(terminalB, TipoComprobanteFiscal.RegimenesEspeciales, 1001, 1100), CancellationToken.None)));
        Assert.Contains("no cabe en ningún rango", fuera.Message);

        // Contiguo sí: la caja B toma 21–40.
        var compB = await ConServicioAsync(s => s.GuardarComprobanteDeCajaAsync(
            new GuardarComprobanteCajaDto(terminalB, TipoComprobanteFiscal.RegimenesEspeciales, 21, 40), CancellationToken.None));
        Assert.Equal((21L, 40L), (compB.Bloque!.Desde, compB.Bloque.Hasta));
    }

    [Fact]
    public async Task La_venta_confirma_su_e_ncf_y_se_rechazan_los_ajenos_repetidos_o_ausentes()
    {
        var producto = await CrearProductoAsync("SEC-1");
        var (http, _) = await RegistrarCajaAsync();
        var (httpOtra, _) = await RegistrarCajaAsync();
        var mia = (await SolicitarAsync(http, TipoComprobanteFiscal.Consumo)).Asignacion!;
        var ajena = (await SolicitarAsync(httpOtra, TipoComprobanteFiscal.Consumo)).Asignacion!;
        var turno = Guid.CreateVersion7();
        string ENcf(long n) => NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, n);

        var resultados = await EnviarAsync(http,
            AbrirTurno(turno, 1),
            Vender(turno, producto, 2, 1, ENcf(mia.Desde)),
            Vender(turno, producto, 3, 2, ENcf(ajena.Desde)),
            Vender(turno, producto, 4, 3, ENcf(mia.Desde)),
            Vender(turno, producto, 5, 4, null),
            Vender(turno, producto, 6, 5, "E310000000001", tipo: 31, documento: "101000001"),
            Vender(turno, producto, 7, 6, ENcf(mia.Desde + 1)));

        Assert.Equal(
            [EstadosOperacionSync.Procesada, EstadosOperacionSync.Procesada, EstadosOperacionSync.Rechazada, EstadosOperacionSync.Rechazada,
             EstadosOperacionSync.Rechazada, EstadosOperacionSync.Rechazada, EstadosOperacionSync.Procesada],
            resultados.Select(r => r.Estado));
        Assert.Contains("no pertenece a ninguna secuencia asignada", resultados[2].Error);
        Assert.Contains("ya fue usado", resultados[3].Error);
        Assert.Contains("sin e-NCF", resultados[4].Error);
        Assert.Contains("no pertenece", resultados[5].Error);

        var asignacion = await AsignacionAsync(mia.Id);
        Assert.Equal(2, asignacion.Usadas);
        Assert.Equal(mia.Desde + 1, asignacion.UltimaUsada);

        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var primerENcf = ENcf(mia.Desde);
        var venta = await db.Ventas.SingleAsync(v => v.ENcf == primerENcf);
        Assert.Equal(Vence, venta.ENcfVence);
        Assert.Equal(4, await db.OperacionesRecibidas.CountAsync(o => o.Estado == EstadoOperacionRecibida.Rechazada && o.TerminalId == venta.TerminalId));
    }

    [Fact]
    public async Task Asignacion_manual_nace_inactiva_se_edita_activa_y_la_caja_la_recibe_al_activar()
    {
        await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.CreditoFiscal, 1, 1000, Vence), CancellationToken.None));
        var (http, terminalId) = await RegistrarCajaAsync();

        var creada = await ConServicioAsync(s => s.CrearAsignacionManualAsync(
            new CrearAsignacionManualDto(TipoComprobanteFiscal.CreditoFiscal, terminalId, 50), CancellationToken.None));
        Assert.Equal(EstadoAsignacion.Inactiva, creada.Estado);
        Assert.Equal(50, creada.Hasta - creada.Desde + 1);

        // Inactiva: la caja todavía no la recibe.
        var antes = await http.GetFromJsonAsync<SecuenciasCajaResponse>(RutasApi.Secuencias);
        Assert.DoesNotContain(antes!.Asignaciones, a => a.Tipo == (int)TipoComprobanteFiscal.CreditoFiscal);

        // Editar la cantidad mientras es la cola: 50 -> 30, mismos números desde el inicio.
        var editada = await ConServicioAsync(s => s.EditarAsignacionInactivaAsync(new EditarAsignacionDto(creada.Id, 30), CancellationToken.None));
        Assert.Equal(30, editada.Hasta - editada.Desde + 1);
        Assert.Equal(creada.Desde, editada.Desde);

        // Activar: la caja ya la recibe en su próxima sincronización.
        await ConServicioAsync(async s => { await s.ActivarAsignacionAsync(editada.Id, CancellationToken.None); return true; });
        var despues = await http.GetFromJsonAsync<SecuenciasCajaResponse>(RutasApi.Secuencias);
        Assert.Contains(despues!.Asignaciones, a => a.Tipo == (int)TipoComprobanteFiscal.CreditoFiscal && a.Desde == editada.Desde && a.Hasta == editada.Hasta);

        // Ya activa, no se edita ni se elimina.
        await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(s =>
            s.EditarAsignacionInactivaAsync(new EditarAsignacionDto(editada.Id, 10), CancellationToken.None)));
        await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(async s =>
            { await s.EliminarAsignacionInactivaAsync(editada.Id, CancellationToken.None); return true; }));

        // Un segundo bloque (cola): al eliminarlo, sus números vuelven al pool.
        var disponiblesAntes = (await ConServicioAsync(s => s.ListarRangosAsync(CancellationToken.None)))
            .Single(r => r.Tipo == TipoComprobanteFiscal.CreditoFiscal).Disponibles;
        var cola = await ConServicioAsync(s => s.CrearAsignacionManualAsync(
            new CrearAsignacionManualDto(TipoComprobanteFiscal.CreditoFiscal, terminalId, 40), CancellationToken.None));
        await ConServicioAsync(async s => { await s.EliminarAsignacionInactivaAsync(cola.Id, CancellationToken.None); return true; });
        var disponiblesDespues = (await ConServicioAsync(s => s.ListarRangosAsync(CancellationToken.None)))
            .Single(r => r.Tipo == TipoComprobanteFiscal.CreditoFiscal).Disponibles;
        Assert.Equal(disponiblesAntes, disponiblesDespues);
    }

    [Fact]
    public async Task Anular_lo_no_asignado_respeta_los_tramos_de_las_cajas_y_lo_anulado_no_se_asigna()
    {
        var rangoId = await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.GastosMenores, 1001, 1100, Vence), CancellationToken.None));
        var (_, terminalId) = await RegistrarCajaAsync();

        // Tramo a mano en medio del rango: quedan sin asignar 1001–1040 y 1061–1100.
        await ConServicioAsync(s => s.GuardarComprobanteDeCajaAsync(
            new GuardarComprobanteCajaDto(terminalId, TipoComprobanteFiscal.GastosMenores, 1041, 1060), CancellationToken.None));

        await servidor.EjecutarAsync<IFacturacionService, Guid>(s => s.AnularNoAsignadosDeRangoAsync(rangoId, CancellationToken.None));

        // Se anulan solo los huecos: el tramo de la caja nunca.
        var anuladas = (await servidor.EjecutarAsync<IFacturacionService, IReadOnlyList<AnulacionDto>>(s => s.ListarAnulacionesAsync(CancellationToken.None)))
            .Where(a => a.Tipo == TipoComprobanteFiscal.GastosMenores).OrderBy(a => a.Desde).Select(a => (a.Desde, a.Hasta)).ToList();
        Assert.Equal(new[] { (1001L, 1040L), (1061L, 1100L) }, anuladas);
        Assert.Equal(0, (await ConServicioAsync(s => s.ListarRangosAsync(CancellationToken.None))).Single(r => r.Id == rangoId).Disponibles);

        // Lo anulado ya no se puede asignar, ni ampliando el tramo de la caja.
        var error = await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(s => s.GuardarComprobanteDeCajaAsync(
            new GuardarComprobanteCajaDto(terminalId, TipoComprobanteFiscal.GastosMenores, 1041, 1070), CancellationToken.None)));
        Assert.Contains("ya anulados", error.Message);
    }

    [Fact]
    public async Task La_vista_por_caja_lista_los_tipos_con_su_bloque_editable_y_los_rangos()
    {
        await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.NotaCredito, 1, 1000, Vence), CancellationToken.None));
        var (_, terminalId) = await RegistrarCajaAsync();

        var comprobantes = await ConServicioAsync(s => s.ListarComprobantesDeCajaAsync(terminalId, CancellationToken.None));

        // Aparecen todos los tipos admitidos; E34 trae su rango vigente y todavía no tiene bloque.
        var notaCredito = Assert.Single(comprobantes, c => c.Tipo == TipoComprobanteFiscal.NotaCredito);
        Assert.Null(notaCredito.Bloque);
        Assert.NotEmpty(notaCredito.Rangos);
        Assert.Contains(comprobantes, c => c.Tipo == TipoComprobanteFiscal.Compras);

        // Al asignar a mano un tramo, aparece como bloque activo editable de la caja.
        await ConServicioAsync(s => s.GuardarComprobanteDeCajaAsync(
            new GuardarComprobanteCajaDto(terminalId, TipoComprobanteFiscal.NotaCredito, 1, 30), CancellationToken.None));

        comprobantes = await ConServicioAsync(s => s.ListarComprobantesDeCajaAsync(terminalId, CancellationToken.None));
        var bloque = comprobantes.Single(c => c.Tipo == TipoComprobanteFiscal.NotaCredito).Bloque;
        Assert.NotNull(bloque);
        Assert.Equal(EstadoAsignacion.Activa, bloque!.Estado);
        Assert.Equal(30, bloque.Hasta - bloque.Desde + 1);
    }

    [Fact]
    public async Task Mover_restantes_pasa_la_cola_sin_usar_a_otra_caja_como_bloque_inactivo()
    {
        await ConServicioAsync(s => s.RegistrarRangoAsync(new RegistrarRangoDto(TipoComprobanteFiscal.Compras, 1, 1000, Vence), CancellationToken.None));
        var (_, terminalA) = await RegistrarCajaAsync();
        var (httpB, terminalB) = await RegistrarCajaAsync();

        // Bloque en la caja A (nace inactivo); se activa para que sea el escenario real de "mover restantes".
        var origen = await ConServicioAsync(s => s.CrearAsignacionManualAsync(
            new CrearAsignacionManualDto(TipoComprobanteFiscal.Compras, terminalA, 50), CancellationToken.None));
        await ConServicioAsync(async s => { await s.ActivarAsignacionAsync(origen.Id, CancellationToken.None); return true; });

        // No se puede mover a la misma caja.
        await Assert.ThrowsAsync<DominioException>(() => ConServicioAsync(async s =>
            { await s.MoverRestantesAsync(new MoverRestantesDto(origen.Id, terminalA, 20), CancellationToken.None); return true; }));

        await ConServicioAsync(async s =>
            { await s.MoverRestantesAsync(new MoverRestantesDto(origen.Id, terminalB, 20), CancellationToken.None); return true; });

        var asignaciones = await ConServicioAsync(s => s.ListarAsignacionesAsync(CancellationToken.None));
        var recortado = asignaciones.Single(a => a.Id == origen.Id);
        Assert.Equal(30, recortado.Hasta - recortado.Desde + 1);   // la caja A conserva las primeras 30

        var movido = asignaciones.Single(a => a.TerminalId == terminalB && a.Tipo == TipoComprobanteFiscal.Compras);
        Assert.Equal(EstadoAsignacion.Inactiva, movido.Estado);   // en el destino nace inactivo
        Assert.Equal(recortado.Hasta + 1, movido.Desde);          // contiguo al origen recortado
        Assert.Equal(origen.Hasta, movido.Hasta);
        Assert.Equal(20, movido.Hasta - movido.Desde + 1);

        // Hasta activarlo, la caja B no lo recibe.
        var deB = await httpB.GetFromJsonAsync<SecuenciasCajaResponse>(RutasApi.Secuencias);
        Assert.DoesNotContain(deB!.Asignaciones, a => a.Tipo == (int)TipoComprobanteFiscal.Compras);
    }

    [Fact]
    public async Task El_latido_informa_el_consumo_y_la_baja_congela_para_conciliar()
    {
        var producto = await CrearProductoAsync("SEC-2");
        var (http, terminalId) = await RegistrarCajaAsync();
        var (httpOtra, _) = await RegistrarCajaAsync();
        var bloque = (await SolicitarAsync(http, TipoComprobanteFiscal.Consumo)).Asignacion!;
        var ajeno = (await SolicitarAsync(httpOtra, TipoComprobanteFiscal.Consumo)).Asignacion!;
        var turno = Guid.CreateVersion7();

        // Llegan 2 ventas; la caja informa que usó 5 números (3 siguen sin llegar).
        await EnviarAsync(http,
            AbrirTurno(turno, 1),
            Vender(turno, producto, 2, 1, NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, bloque.Desde)),
            Vender(turno, producto, 3, 2, NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, bloque.Desde + 1)));
        var latido = await http.PostAsJsonAsync(RutasApi.Latido, new LatidoRequest("0.1.0", 3, DateTimeOffset.UtcNow, 50_000,
            [new ConsumoSecuenciaSync(bloque.Id, bloque.Desde + 4), new ConsumoSecuenciaSync(ajeno.Id, ajeno.Hasta)]));
        latido.EnsureSuccessStatusCode();

        var antes = await AsignacionAsync(bloque.Id);
        Assert.Equal(bloque.Desde + 4, antes.UltimaReportada);
        Assert.Equal(bloque.Hasta - bloque.Desde - 4, antes.Restantes);
        Assert.Null((await AsignacionAsync(ajeno.Id)).UltimaReportada);   // una caja no puede informar por otra

        await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(terminalId, CancellationToken.None));
        Assert.Equal(EstadoAsignacion.Congelada, (await AsignacionAsync(bloque.Id)).Estado);
        Assert.Contains(await ConServicioAsync(s => s.ObtenerAlertasAsync(CancellationToken.None)), a => a.Mensaje.Contains("pendientes de conciliar"));

        var conciliada = await ConServicioAsync(s => s.ConciliarAsync(bloque.Id, CancellationToken.None));

        Assert.Equal(EstadoAsignacion.Conciliada, conciliada.Estado);
        Assert.Equal(2, conciliada.Usadas);
        Assert.Equal(3, conciliada.Inciertas);
        Assert.Equal(bloque.Desde + 5, conciliada.AnularDesde);
        Assert.Equal(bloque.Hasta, conciliada.AnularHasta);
        Assert.NotNull(conciliada.ConciliadaEn);
        Assert.Contains(await ConServicioAsync(s => s.ObtenerAlertasAsync(CancellationToken.None)), a => a.Mensaje.Contains("ANECF"));

        // La caja dada de baja ya no recibe secuencias.
        Assert.False((await http.GetAsync(RutasApi.Secuencias)).IsSuccessStatusCode);
    }
}
