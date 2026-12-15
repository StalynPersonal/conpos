using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Aplicacion.Servicios;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

public sealed class SincronizacionLocalTests : IAsyncLifetime
{
    private CajaPruebas _caja = null!;

    public async Task InitializeAsync() => _caja = await CajaPruebas.CrearAsync();

    public async Task DisposeAsync() => await _caja.DisposeAsync();

    private IAlmacenSincronizacion Almacen => _caja.Obtener<IAlmacenSincronizacion>();

    [Fact]
    public async Task Aplicar_agrega_actualiza_y_adelanta_el_cursor()
    {
        var und = Guid.CreateVersion7();
        var lista = Guid.CreateVersion7();
        var producto = Guid.CreateVersion7();
        var precio = Guid.CreateVersion7();

        await Almacen.AplicarAsync(EntidadesSincronizadas.Unidades, [new UnidadSync(und, "UND", "Unidad", false, true, 10, false)], CancellationToken.None);
        await Almacen.AplicarAsync(EntidadesSincronizadas.ListasPrecio, [new ListaPrecioSync(lista, "Detalle", true, true, 11, false)], CancellationToken.None);
        await Almacen.AplicarAsync(EntidadesSincronizadas.Productos,
            [new ProductoSync(producto, "TUB-1", "7461", "Tubo", null, Guid.CreateVersion7(), null, und, 18, 5, true, 12, false)], CancellationToken.None);
        await Almacen.AplicarAsync(EntidadesSincronizadas.Precios, [new PrecioSync(precio, producto, lista, 0, 145m, null, 13, false)], CancellationToken.None);

        var catalogo = _caja.Obtener<ICatalogoLocal>();
        Assert.Equal(145m, (await catalogo.CalcularPrecioAsync(producto, 1, und, null, CancellationToken.None)).Total);

        // Llega un precio nuevo para el mismo escalón: se actualiza la fila (no se duplica).
        await Almacen.AplicarAsync(EntidadesSincronizadas.Precios, [new PrecioSync(precio, producto, lista, 0, 160m, null, 20, false)], CancellationToken.None);

        Assert.Equal(160m, (await catalogo.CalcularPrecioAsync(producto, 1, und, null, CancellationToken.None)).Total);
        Assert.Equal(20, await Almacen.ObtenerCursorAsync(EntidadesSincronizadas.Precios, CancellationToken.None));
        Assert.Equal(12, await Almacen.ObtenerCursorAsync(EntidadesSincronizadas.Productos, CancellationToken.None));

        // Borrado en el servidor: llega marcado y la caja deja de venderlo.
        await Almacen.AplicarAsync(EntidadesSincronizadas.Productos,
            [new ProductoSync(producto, "TUB-1", "7461", "Tubo", null, Guid.CreateVersion7(), null, und, 18, 5, true, 21, true)], CancellationToken.None);
        Assert.Null(await catalogo.ObtenerParaVentaAsync("TUB-1", CancellationToken.None));

        await using var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        Assert.Equal(1, await db.PreciosProducto.CountAsync());
    }

    [Fact]
    public async Task Roles_y_usuarios_se_actualizan_con_sus_permisos_y_estado()
    {
        var rol = Guid.CreateVersion7();
        var usuario = Guid.CreateVersion7();
        var hash = HasherContrasena.Hash("Clave12345");

        await Almacen.AplicarAsync(EntidadesSincronizadas.Roles, [new RolCajaResponse(rol, "Cajero", [Permisos.Vender], 1, false)], CancellationToken.None);
        await Almacen.AplicarAsync(EntidadesSincronizadas.Usuarios,
            [new UsuarioCajaResponse(usuario, "ana", "Ana", hash, null, rol, true, 2, false)], CancellationToken.None);
        await Almacen.AplicarAsync(EntidadesSincronizadas.Roles,
            [new RolCajaResponse(rol, "Cajero", [Permisos.Vender, Permisos.AplicarDescuento], 3, false)], CancellationToken.None);
        await Almacen.AplicarAsync(EntidadesSincronizadas.Usuarios,
            [new UsuarioCajaResponse(usuario, "ana", "Ana Pérez", hash, null, rol, false, 4, false)], CancellationToken.None);

        var local = await _caja.Obtener<IAlmacenLocal>().ObtenerUsuarioAsync("ana", CancellationToken.None);
        Assert.NotNull(local);
        Assert.False(local.Activo);
        Assert.Equal("Ana Pérez", local.NombreCompleto);
        Assert.Contains(Permisos.AplicarDescuento, local.Permisos);
    }

    [Fact]
    public async Task Las_existencias_del_servidor_reemplazan_la_conocida()
    {
        var producto = Guid.CreateVersion7();
        var almacen = Guid.CreateVersion7();

        await Almacen.AplicarAsync(EntidadesSincronizadas.Existencias, [new ExistenciaSync(producto, almacen, 40, 5)], CancellationToken.None);
        await Almacen.AplicarAsync(EntidadesSincronizadas.Existencias, [new ExistenciaSync(producto, almacen, 37, 9)], CancellationToken.None);

        await using var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        var conocida = await db.ExistenciasConocidas.SingleAsync();
        Assert.Equal(37m, conocida.CantidadServidor);
        Assert.Equal(9, conocida.VersionServidor);
    }

    [Fact]
    public async Task Las_rechazadas_dejan_de_enviarse_y_se_listan()
    {
        await using (var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync())
        {
            db.OperacionesPendientes.AddRange(
                new OperacionPendiente { Secuencia = 1, Tipo = OperacionPendiente.TurnoAbierto, EntidadId = Guid.CreateVersion7(), Fecha = DateTimeOffset.UtcNow },
                new OperacionPendiente { Secuencia = 2, Tipo = OperacionPendiente.MovimientoCaja, EntidadId = Guid.CreateVersion7(), Fecha = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        var pendientes = await Almacen.ObtenerPendientesAsync(10, CancellationToken.None);
        Assert.Equal([1L, 2L], pendientes.Select(p => p.Secuencia));

        await Almacen.MarcarResultadosAsync(
        [
            new ResultadoOperacionSync(pendientes[0].Id, EstadosOperacionSync.Procesada, null),
            new ResultadoOperacionSync(pendientes[1].Id, EstadosOperacionSync.Rechazada, "El turno pertenece a otra caja."),
        ], CancellationToken.None);

        Assert.Empty(await Almacen.ObtenerPendientesAsync(10, CancellationToken.None));
        Assert.Equal(0, await Almacen.ContarPendientesAsync(CancellationToken.None));
        var rechazada = Assert.Single(await Almacen.ListarRechazadasAsync(CancellationToken.None));
        Assert.Equal("El turno pertenece a otra caja.", rechazada.Error);
    }

    [Fact]
    public async Task Recibir_asignaciones_otra_vez_no_reinicia_lo_consumido()
    {
        var secuencias = _caja.Obtener<ISecuenciasLocales>();
        var vence = DateOnly.FromDateTime(DateTime.Today.AddYears(1));
        var primera = new AsignacionSecuenciaSync(Guid.CreateVersion7(), 32, 1, 100, vence);

        Assert.Equal(1, await secuencias.GuardarAsignacionesAsync([primera], CancellationToken.None));
        Assert.Empty(await secuencias.ObtenerConsumoAsync(CancellationToken.None));

        // La caja usó 30 números (lo hace la venta); el servidor vuelve a mandar la misma asignación y una nueva.
        await using (var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync())
        {
            await db.SecuenciasNcf.Where(s => s.Id == primera.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.Siguiente, 31));
        }

        var segunda = new AsignacionSecuenciaSync(Guid.CreateVersion7(), 32, 101, 200, vence);
        Assert.Equal(1, await secuencias.GuardarAsignacionesAsync([primera, segunda], CancellationToken.None));

        Assert.Equal(170, await secuencias.ContarRestantesAsync(TipoComprobanteFiscal.Consumo, CancellationToken.None));
        var consumo = Assert.Single(await secuencias.ObtenerConsumoAsync(CancellationToken.None));
        Assert.Equal((primera.Id, 30L), (consumo.AsignacionId, consumo.UltimaUsada));
        var resumen = Assert.Single(await secuencias.ResumirAsync(CancellationToken.None));
        Assert.Equal("E320000000031", resumen.ProximoENcf);
    }

    [Fact]
    public async Task Los_cambios_del_tramo_en_el_panel_llegan_a_la_caja()
    {
        var secuencias = _caja.Obtener<ISecuenciasLocales>();
        var vence = DateOnly.FromDateTime(DateTime.Today.AddYears(1));
        var consumo = new AsignacionSecuenciaSync(Guid.CreateVersion7(), 32, 1, 1000, vence);
        var credito = new AsignacionSecuenciaSync(Guid.CreateVersion7(), 31, 1, 100, vence);
        var gobierno = new AsignacionSecuenciaSync(Guid.CreateVersion7(), 45, 1, 50, vence);
        await secuencias.GuardarAsignacionesAsync([consumo, credito, gobierno], CancellationToken.None);

        // La caja emitió 1–30 del E32 y 1–5 del E31.
        await using (var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync())
        {
            await db.SecuenciasNcf.Where(s => s.Id == consumo.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.Siguiente, 31));
            await db.SecuenciasNcf.Where(s => s.Id == credito.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.Siguiente, 6));
        }

        // En el panel: el E32 se recortó a 1–800 (801–1000 pasó a otra caja) y vence antes; el E31 y el E45 se quitaron.
        var vencePronto = vence.AddMonths(-3);
        await secuencias.GuardarAsignacionesAsync([consumo with { Hasta = 800, Vencimiento = vencePronto }], CancellationToken.None);

        Assert.Equal(770, await secuencias.ContarRestantesAsync(TipoComprobanteFiscal.Consumo, CancellationToken.None));
        var resumen = Assert.Single(await secuencias.ResumirAsync(CancellationToken.None));
        Assert.Equal((TipoComprobanteFiscal.Consumo, (DateOnly?)vencePronto), (resumen.Tipo, resumen.Vence));
        Assert.Equal(0, await secuencias.ContarRestantesAsync(TipoComprobanteFiscal.CreditoFiscal, CancellationToken.None));
        Assert.Equal(0, await secuencias.ContarRestantesAsync(TipoComprobanteFiscal.Gubernamental, CancellationToken.None));

        // Lo ya emitido del tramo quitado se sigue reportando al servidor; el que no se usó desaparece.
        var reportado = await secuencias.ObtenerConsumoAsync(CancellationToken.None);
        Assert.Contains(reportado, c => c.AsignacionId == credito.Id && c.UltimaUsada == 5);
        Assert.Contains(reportado, c => c.AsignacionId == consumo.Id && c.UltimaUsada == 30);
        await using (var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync())
        {
            Assert.False(await db.SecuenciasNcf.AnyAsync(s => s.Id == gobierno.Id));
        }

        // Si el tramo se mueve más adelante (redefinir), la caja salta al inicio nuevo sin volver atrás.
        await secuencias.GuardarAsignacionesAsync([consumo with { Desde = 2001, Hasta = 2500 }], CancellationToken.None);
        Assert.Equal("E320000002001", Assert.Single(await secuencias.ResumirAsync(CancellationToken.None)).ProximoENcf);
    }

    [Fact]
    public async Task Sin_registro_no_sincroniza_y_lo_informa()
    {
        var resultado = await _caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None);

        Assert.False(resultado.Exitosa);
        Assert.Contains("no está registrada", resultado.Mensaje);
        Assert.Same(resultado, _caja.Obtener<IMotorSincronizacion>().Ultimo);
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(1, 60)]
    [InlineData(2, 120)]
    [InlineData(3, 240)]
    [InlineData(4, 300)]
    [InlineData(10, 300)]
    public void La_espera_crece_al_fallar_hasta_cinco_minutos(int fallos, int segundos) =>
        Assert.Equal(TimeSpan.FromSeconds(segundos), MotorSincronizacion.Espera(TimeSpan.FromSeconds(60), fallos));
}
