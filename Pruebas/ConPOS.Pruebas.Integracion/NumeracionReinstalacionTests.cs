using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ConPOS.Pruebas.Integracion;

/// <summary>
/// Flujo 3.2 (Caso 2, sin respaldo): una caja se pierde y se reinstala reusando su número en la sucursal. Como el número
/// de documentos viaja por el código de caja (sucursal + número), el servidor le dice hasta dónde numeró la caja anterior
/// y la reinstalada continúa la numeración de ventas y turnos en vez de repetir desde el 1.
/// </summary>
public sealed class NumeracionReinstalacionTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private EntornoIntegracion Entorno => new(servidor);

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 1), CancellationToken.None));
        await servidor.AsegurarRangoAsync(TipoComprobanteFiscal.Consumo);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task VenderAsync(CajaConectada caja)
    {
        var producto = (await caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("REINST-1", CancellationToken.None))!;
        await caja.Obtener<IVentaEnCurso>().AgregarAsync(producto, 1, producto.UnidadSugeridaId, CancellationToken.None);
        var cobro = await caja.Obtener<IPuntoVentaService>().CobrarAsync(
            [new DatosPago(MetodoPago.Efectivo, 100m, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
        Assert.True(cobro.Exitoso, cobro.Error);
    }

    [Fact]
    public async Task Una_caja_reinstalada_con_el_mismo_numero_continua_la_numeracion_de_documentos()
    {
        await Entorno.ProductoAsync("REINST-1", 100m, 50);

        // ---- La Caja 1 de la sucursal: dos ventas que llegan al servidor y luego se pierde el equipo ----
        string codigoCaja;
        await using (var vieja = await Entorno.CajaListaParaVenderAsync())
        {
            var cfg = (await vieja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!;
            codigoCaja = cfg.CodigoCaja;
            await VenderAsync(vieja);
            await VenderAsync(vieja);
            Assert.True((await vieja.SincronizarAsync()).Exitosa);

            // Sin respaldo: el administrador da de baja la caja (libera el puesto de licencia y el número 1).
            await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(cfg.TerminalId, CancellationToken.None));
        }

        // El número 1 vuelve a ofrecerse como reutilizable en la sucursal.
        var sucursal = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<SucursalDto>>(
            s => s.ListarSucursalesAsync(CancellationToken.None))).First();
        var disponibles = await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<NumeroCajaDisponibleDto>>(
            s => s.ListarNumerosDisponiblesAsync(sucursal.Id, CancellationToken.None));
        Assert.Contains(disponibles, d => d.Numero == 1 && d.Reutilizada);

        // ---- Se reinstala reusando la Caja 1 (UUID nuevo, base vacía) ----
        await using var nueva = await Entorno.CajaListaParaVenderAsync();
        var cfgNueva = (await nueva.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None))!;
        Assert.Equal(codigoCaja, cfgNueva.CodigoCaja); // mismo prefijo de documentos

        await VenderAsync(nueva);
        Assert.True((await nueva.SincronizarAsync()).Exitosa);

        // La venta nueva continúa en el #3 (no repite el #1) y el turno continúa en el #2.
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        var ventas = await db.Ventas.Where(v => v.CodigoCaja == codigoCaja).OrderBy(v => v.Numero).Select(v => v.Numero).ToListAsync();
        Assert.Equal([1L, 2L, 3L], ventas);
        var turnos = await db.Turnos.Where(t => t.CodigoCaja == codigoCaja).OrderBy(t => t.Numero).Select(t => t.Numero).ToListAsync();
        Assert.Equal([1L, 2L], turnos);
    }
}
