using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Aplicacion.Servicios;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConPOS.Pruebas.Caja;

/// <summary>Fase 14 en la caja: respaldo en caliente, restauración sin repetir e-NCF, purga y actualizaciones automáticas.</summary>
public sealed class RespaldosCajaTests : IAsyncLifetime
{
    private const string Clave = "Clave12345";
    private static readonly Guid Bloque = Guid.CreateVersion7();
    private CajaPruebas _caja = null!;

    private static DateOnly Hoy => HoraDominicana.Fecha(DateTimeOffset.UtcNow);

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync();
        var und = new Unidad("UND", "Unidad", false);
        var detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        var clavo = new Producto("CLV-3", null, "Clavo", null, Guid.CreateVersion7(), null, und.Id, TasaItbis.General, 0);
        clavo.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 10m, null)], detalle.Id);
        var roles = Rol.CrearRolesIniciales();

        await using (var db = await DbAsync())
        {
            db.Configuracion.Add(new ConfiguracionLocal
            {
                TerminalId = Guid.CreateVersion7(), NumeroCaja = 4, EmpresaNombre = "Ferretería X", EmpresaRnc = "101000001",
                SucursalNombre = "Centro", AlmacenId = Guid.CreateVersion7(), SecretoProtegido = [1],
            });
            db.AddRange(und, detalle, clavo);
            db.Roles.AddRange(roles);
            db.Usuarios.Add(new Usuario("cajero", "Juan Pérez", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Cajero).Id));
            db.SecuenciasNcf.Add(new SecuenciaLocal
            {
                Id = Bloque, Tipo = TipoComprobanteFiscal.Consumo, Desde = 1, Hasta = 100, Siguiente = 1, Vencimiento = Hoy.AddYears(1),
            });
            await db.SaveChangesAsync();
        }

        await _caja.Obtener<IParametrosLocales>().GuardarAsync(ParametrosCajaDto.Predeterminados with { FormatoPredeterminado = FormatoImpresion.NoImprimir },
            CancellationToken.None);
        Assert.True((await _caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync("cajero", Clave, CancellationToken.None)).Exitoso);
        Assert.True((await _caja.Obtener<ITurnoService>().AbrirAsync(0m, CancellationToken.None)).Exitoso);
    }

    public async Task DisposeAsync() => await _caja.DisposeAsync();

    private Task<CajaDbContext> DbAsync() => _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();

    private async Task<Resultado<VentaRegistradaDto>> VenderAsync()
    {
        var producto = (await _caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("CLV-3", CancellationToken.None))!;
        await _caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, 1, producto.UnidadSugeridaId, CancellationToken.None);
        return await _caja.Obtener<IPuntoVentaService>().CobrarAsync([new DatosPago(MetodoPago.Efectivo, 10m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
    }

    private async Task<List<string>> ENcfsAsync()
    {
        await using var db = await DbAsync();
        return (await db.Ventas.Select(v => v.ENcf!).ToListAsync()).Order().ToList();
    }

    [Fact]
    public async Task Tras_restaurar_no_se_emite_hasta_sincronizar_y_luego_sigue_despues_del_ultimo_numero_conocido()
    {
        var respaldos = _caja.Obtener<IRespaldosCaja>();
        Assert.True((await VenderAsync()).Exitoso);                 // E32 …001
        var respaldo = await respaldos.RespaldarAhoraAsync(CancellationToken.None);
        Assert.StartsWith("caja-4-", respaldo.Nombre);
        Assert.True(respaldo.Bytes > 0);
        Assert.Contains(respaldos.Listar(), r => r.Ruta == respaldo.Ruta && !r.Subido);

        Assert.True((await VenderAsync()).Exitoso);                 // …002 y …003 llegaron al servidor después del respaldo
        Assert.True((await VenderAsync()).Exitoso);
        _caja.Obtener<IVentaEnCurso>().Limpiar();

        var restaurada = await respaldos.RestaurarAsync(respaldo.Ruta, CancellationToken.None);
        Assert.True(restaurada.Exitoso, restaurada.Error);
        Assert.Single(await ENcfsAsync());                           // la base volvió al momento del respaldo
        Assert.NotNull((await _caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.RestauradaEn);
        Assert.Contains(respaldos.Listar(), r => r.Nombre.EndsWith("-antes-de-restaurar.db")); // copia de lo que había

        // Sin sincronizar no se vende con comprobante: si no, repetiría el …002.
        var bloqueada = await VenderAsync();
        Assert.False(bloqueada.Exitoso);
        Assert.Contains("restauró desde un respaldo", bloqueada.Error);
        _caja.Obtener<IVentaEnCurso>().Limpiar();

        // La sincronización trae del servidor el último número usado del bloque (el 3) y confirma que está al día.
        var secuencias = _caja.Obtener<ISecuenciasLocales>();
        await secuencias.GuardarAsignacionesAsync([new AsignacionSecuenciaSync(Bloque, 32, 1, 100, Hoy.AddYears(1), UltimaUsada: 3)], CancellationToken.None);
        await secuencias.ConfirmarAlDiaAsync(new NumerosCajaSync(3, 0, 0, 0, 0), CancellationToken.None);

        Assert.True((await VenderAsync()).Exitoso);
        Assert.Equal([NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, 1), NumeroENcf.Formatear(TipoComprobanteFiscal.Consumo, 4)], await ENcfsAsync());
        Assert.Null((await _caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.RestauradaEn);
    }

    [Fact]
    public async Task Un_bloque_que_el_servidor_sabe_agotado_no_se_vuelve_a_usar_y_uno_que_va_atras_no_retrocede()
    {
        var secuencias = _caja.Obtener<ISecuenciasLocales>();
        var agotado = Guid.CreateVersion7();
        await secuencias.GuardarAsignacionesAsync(
        [
            new AsignacionSecuenciaSync(agotado, 31, 500, 510, Hoy.AddYears(1), UltimaUsada: 510),
            new AsignacionSecuenciaSync(Bloque, 32, 1, 100, Hoy.AddYears(1), UltimaUsada: null),
        ], CancellationToken.None);

        Assert.Equal(0, await secuencias.ContarRestantesAsync(TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None));
        Assert.True((await VenderAsync()).Exitoso);
        await secuencias.GuardarAsignacionesAsync([new AsignacionSecuenciaSync(Bloque, 32, 1, 100, Hoy.AddYears(1), UltimaUsada: 0)], CancellationToken.None);
        Assert.Equal(99, await secuencias.ContarRestantesAsync(TipoComprobanteFiscal.Consumo, CancellationToken.None)); // no retrocede
    }

    [Fact]
    public async Task No_se_restaura_el_respaldo_de_otra_caja_ni_un_archivo_cualquiera()
    {
        await using var otra = await CajaPruebas.CrearAsync();
        await using (var db = await otra.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync())
        {
            db.Configuracion.Add(new ConfiguracionLocal { TerminalId = Guid.CreateVersion7(), NumeroCaja = 9, EmpresaNombre = "X", SecretoProtegido = [1] });
            await db.SaveChangesAsync();
        }

        var ajeno = await otra.Obtener<IRespaldosCaja>().RespaldarAhoraAsync(CancellationToken.None);
        var cualquiera = Path.Combine(Path.GetTempPath(), $"no-es-caja-{Guid.NewGuid():N}.db");
        await File.WriteAllTextAsync(cualquiera, "hola");
        try
        {
            var respaldos = _caja.Obtener<IRespaldosCaja>();
            Assert.Contains("otra caja", (await respaldos.RestaurarAsync(ajeno.Ruta, CancellationToken.None)).Error);
            Assert.Contains("no es un respaldo", (await respaldos.RestaurarAsync(cualquiera, CancellationToken.None)).Error);
            Assert.Null((await _caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!.RestauradaEn);
        }
        finally
        {
            File.Delete(cualquiera);
        }
    }

    [Fact]
    public async Task La_purga_borra_solo_lo_ya_sincronizado_y_viejo()
    {
        var hace40 = DateTimeOffset.UtcNow.AddDays(-40);
        var hace100 = DateTimeOffset.UtcNow.AddDays(-100);
        await using (var db = await DbAsync())
        {
            db.OperacionesPendientes.AddRange(
                new OperacionPendiente { Secuencia = 900, Tipo = OperacionPendiente.Venta, Fecha = hace40, Enviada = true, EnviadaEn = hace40 },
                new OperacionPendiente { Secuencia = 901, Tipo = OperacionPendiente.Venta, Fecha = hace40, Enviada = true, EnviadaEn = hace40, Rechazada = true },
                new OperacionPendiente { Secuencia = 902, Tipo = OperacionPendiente.Venta, Fecha = hace40 });
            db.MovimientosInventario.AddRange(
                new MovimientoInventarioLocal { Id = Guid.CreateVersion7(), Tipo = TipoMovimiento.Venta, Cantidad = 1, Fecha = hace40, Sincronizado = true, SincronizadoEn = hace40 },
                new MovimientoInventarioLocal { Id = Guid.CreateVersion7(), Tipo = TipoMovimiento.Venta, Cantidad = 1, Fecha = hace40 });
            db.Comprobantes.AddRange(
                new ComprobanteLocal { VentaId = Guid.CreateVersion7(), ENcf = "E320000000901", Estado = EstadoFiscal.Aceptado, Xml = "<x/>", FechaFirma = hace100 },
                new ComprobanteLocal { VentaId = Guid.CreateVersion7(), ENcf = "E320000000902", Estado = EstadoFiscal.Rechazado, Xml = "<x/>", FechaFirma = hace100 });
            await db.SaveChangesAsync();
        }

        await _caja.Obtener<IRespaldosCaja>().RespaldarAhoraAsync(CancellationToken.None); // la purga va después de cada respaldo

        await using var lectura = await DbAsync();
        Assert.Equal([901L, 902L], await lectura.OperacionesPendientes.Where(o => o.Secuencia >= 900).Select(o => o.Secuencia).OrderBy(s => s).ToListAsync());
        var hace30 = DateTimeOffset.UtcNow.AddDays(-30);
        Assert.Equal(1, await lectura.MovimientosInventario.CountAsync(m => m.Fecha < hace30)); // queda el no sincronizado
        Assert.Null((await lectura.Comprobantes.SingleAsync(c => c.ENcf == "E320000000901")).Xml);
        Assert.NotNull((await lectura.Comprobantes.SingleAsync(c => c.ENcf == "E320000000902")).Xml); // rechazado: se conserva
    }

    [Fact]
    public async Task La_actualizacion_se_revisa_como_mucho_cada_hora_y_queda_lista_para_instalarse_al_cerrar()
    {
        var reloj = new RelojManual(DateTimeOffset.UtcNow);
        var actualizador = new ActualizadorFalso { Disponible = null };
        var servicio = new ActualizacionesCaja(actualizador, reloj, NullLogger<ActualizacionesCaja>.Instance);

        await servicio.RevisarAsync(CancellationToken.None);
        actualizador.Disponible = "1.1.0";
        await servicio.RevisarAsync(CancellationToken.None);       // antes de una hora: no vuelve a preguntar
        Assert.Equal(1, actualizador.Revisiones);
        Assert.Null(servicio.VersionLista);
        Assert.False(servicio.ReiniciarParaActualizar());

        reloj.Avanzar(ActualizacionesCaja.Frecuencia);
        await servicio.RevisarAsync(CancellationToken.None);
        Assert.Equal("1.1.0", servicio.VersionLista);
        await servicio.RevisarAsync(CancellationToken.None);       // ya está lista: no descarga otra vez
        Assert.Equal(2, actualizador.Revisiones);
        Assert.True(servicio.ReiniciarParaActualizar());
        Assert.True(actualizador.Reiniciado);

        // Sin instalar (ejecutándose desde Visual Studio) o si falla la descarga, no pasa nada.
        var fallido = new ActualizacionesCaja(new ActualizadorFalso { Falla = true }, reloj, NullLogger<ActualizacionesCaja>.Instance);
        await fallido.RevisarAsync(CancellationToken.None);
        Assert.Null(fallido.VersionLista);
        var noInstalada = new ActualizadorFalso { Instalada = false, Disponible = "2.0.0" };
        await new ActualizacionesCaja(noInstalada, reloj, NullLogger<ActualizacionesCaja>.Instance).RevisarAsync(CancellationToken.None);
        Assert.Equal(0, noInstalada.Revisiones);
    }

    private sealed class RelojManual(DateTimeOffset inicio) : TimeProvider
    {
        private DateTimeOffset _ahora = inicio;

        public override DateTimeOffset GetUtcNow() => _ahora;

        public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;
    }

    private sealed class ActualizadorFalso : IActualizadorAplicacion
    {
        public bool Instalada { get; init; } = true;
        public bool Falla { get; init; }
        public string? Disponible { get; set; }
        public int Revisiones { get; private set; }
        public bool Reiniciado { get; private set; }

        public bool EstaInstalada => Instalada;

        public Task<string?> BuscarActualizacionAsync(CancellationToken cancellationToken) => Task.FromResult(Disponible);

        public Task DescargarYAplicarAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string?> PrepararAsync(CancellationToken cancellationToken)
        {
            Revisiones++;
            return Falla ? throw new HttpRequestException("sin red") : Task.FromResult(Disponible);
        }

        public void ReiniciarParaActualizar() => Reiniciado = true;
    }
}
