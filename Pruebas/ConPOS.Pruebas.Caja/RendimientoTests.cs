using System.Diagnostics;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace ConPOS.Pruebas.Caja;

/// <summary>
/// Fase 13: requisitos no funcionales del plan medidos en una caja real (SQLite) con 50,000 productos:
/// búsqueda en menos de 200 ms y venta completa (cobro, e-NCF, inventario, outbox) en menos de 2 s.
/// </summary>
[Trait("Categoria", "Rendimiento")]
public sealed class RendimientoTests(ITestOutputHelper salida) : IAsyncLifetime
{
    public const int Productos = 50_000;
    private static readonly TimeSpan BusquedaMaxima = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan VentaMaxima = TimeSpan.FromSeconds(2);
    private static readonly string[] Nombres =
        ["Martillo", "Clavo", "Tornillo", "Tubería PVC", "Cemento", "Varilla", "Pintura", "Llave", "Alambre", "Bisagra", "Candado", "Brocha"];

    private const string Clave = "Clave12345";
    private CajaPruebas _caja = null!;

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync();
        var und = new Unidad("UND", "Unidad", false);
        var detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        var roles = Rol.CrearRolesIniciales();
        var categoria = Guid.CreateVersion7();

        await using (var db = await DbAsync())
        {
            db.Configuracion.Add(new ConfiguracionLocal
            {
                TerminalId = Guid.CreateVersion7(), NumeroCaja = 1, EmpresaNombre = "Ferretería X", EmpresaRnc = "101000001",
                SucursalNombre = "Centro", AlmacenId = Guid.CreateVersion7(), SecretoProtegido = [1],
            });
            db.AddRange(und, detalle);
            db.Roles.AddRange(roles);
            db.Usuarios.Add(new Usuario("cajero", "Juan Pérez", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Cajero).Id));
            db.SecuenciasNcf.Add(new SecuenciaLocal
            {
                Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 1, Hasta = 1000, Siguiente = 1,
                Vencimiento = HoraDominicana.Fecha(DateTimeOffset.UtcNow).AddYears(1),
            });
            await db.SaveChangesAsync();
        }

        // 50,000 productos con su precio, en lotes.
        var reloj = Stopwatch.StartNew();
        for (var lote = 0; lote < Productos / 5_000; lote++)
        {
            await using var db = await DbAsync();
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            for (var i = lote * 5_000 + 1; i <= (lote + 1) * 5_000; i++)
            {
                var producto = new Producto($"PRD-{i:00000}", $"746{i:0000000000}", $"{Nombres[i % Nombres.Length]} modelo {i}", null, categoria, null,
                    und.Id, TasaItbis.General, 0);
                producto.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 100m + i % 50, null)], detalle.Id);
                db.Productos.Add(producto);
            }

            await db.SaveChangesAsync();
        }

        salida.WriteLine($"Carga de {Productos:N0} productos: {reloj.Elapsed.TotalSeconds:N1} s");
        await _caja.Obtener<IParametrosLocales>().GuardarAsync(ParametrosCajaDto.Predeterminados with { FormatoPredeterminado = FormatoImpresion.NoImprimir },
            CancellationToken.None);
        Assert.True((await _caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync("cajero", Clave, CancellationToken.None)).Exitoso);
        Assert.True((await _caja.Obtener<ITurnoService>().AbrirAsync(0m, CancellationToken.None)).Exitoso);
    }

    public async Task DisposeAsync() => await _caja.DisposeAsync();

    private Task<CajaDbContext> DbAsync() => _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();

    /// <summary>Mediana de 5 corridas, después de una de calentamiento.</summary>
    private async Task<TimeSpan> MedirAsync(string nombre, Func<Task> accion)
    {
        await accion();
        var tiempos = new List<TimeSpan>();
        for (var i = 0; i < 5; i++)
        {
            var reloj = Stopwatch.StartNew();
            await accion();
            tiempos.Add(reloj.Elapsed);
        }

        var mediana = tiempos.Order().ElementAt(2);
        salida.WriteLine($"{nombre}: mediana {mediana.TotalMilliseconds:N1} ms (máx. {tiempos.Max().TotalMilliseconds:N1} ms)");
        return mediana;
    }

    [Fact]
    public async Task Con_50000_productos_la_busqueda_tarda_menos_de_200_ms()
    {
        var catalogo = _caja.Obtener<ICatalogoLocal>();
        Assert.Equal(Productos, await (await DbAsync()).Productos.CountAsync());

        var casos = new (string Nombre, string Texto, Action<IReadOnlyList<ProductoEncontradoDto>> Verificar)[]
        {
            ("Por nombre (muchos resultados)", "tornillo", r => Assert.Equal(20, r.Count)),
            ("Por parte del nombre", "modelo 4999", r => Assert.NotEmpty(r)),
            ("Por código", "PRD-49999", r => Assert.Equal("PRD-49999", r[0].Codigo)),
            ("Por código de barras", "7460000012345", r => Assert.Equal("PRD-12345", Assert.Single(r).Codigo)),
            ("Sin resultados (recorre todo)", "zzzz-no-existe", Assert.Empty),
        };

        foreach (var (nombre, texto, verificar) in casos)
        {
            IReadOnlyList<ProductoEncontradoDto> resultado = [];
            var tiempo = await MedirAsync(nombre, async () => resultado = await catalogo.BuscarAsync(texto, 20, CancellationToken.None));
            verificar(resultado);
            Assert.True(tiempo < BusquedaMaxima, $"{nombre}: {tiempo.TotalMilliseconds:N0} ms (máximo {BusquedaMaxima.TotalMilliseconds} ms)");
        }

        var escaneo = await MedirAsync("Escaneo (código de barras exacto)",
            async () => Assert.NotNull(await catalogo.ObtenerParaVentaAsync("7460000040000", CancellationToken.None)));
        Assert.True(escaneo < BusquedaMaxima, $"Escaneo: {escaneo.TotalMilliseconds:N0} ms");
    }

    [Fact]
    public async Task Con_50000_productos_una_venta_completa_tarda_menos_de_2_segundos()
    {
        var catalogo = _caja.Obtener<ICatalogoLocal>();
        var venta = _caja.Obtener<IVentaEnCurso>();
        var puntoVenta = _caja.Obtener<IPuntoVentaService>();
        var numero = 1000;

        var tiempo = await MedirAsync("Venta de 3 artículos escaneados", async () =>
        {
            foreach (var codigo in new[] { $"746{numero++:0000000000}", $"746{numero++:0000000000}", $"746{numero++:0000000000}" })
            {
                var producto = (await catalogo.ObtenerParaVentaAsync(codigo, CancellationToken.None))!;
                Assert.True((await venta.AgregarAsync(producto, 2, producto.UnidadSugeridaId, CancellationToken.None)).Exitoso);
            }

            var cobro = await puntoVenta.CobrarAsync([new DatosPago(MetodoPago.Efectivo, venta.Totales.Total, null)], FormatoImpresion.NoImprimir, CancellationToken.None);
            Assert.True(cobro.Exitoso, cobro.Error);
        });

        Assert.True(tiempo < VentaMaxima, $"Venta: {tiempo.TotalMilliseconds:N0} ms (máximo {VentaMaxima.TotalMilliseconds} ms)");
        Assert.Equal(6, await (await DbAsync()).Ventas.CountAsync());
    }
}
