using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Servicios;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Contratos.Secuencias;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Sistema;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConPOS.Pruebas.Infraestructura;

/// <summary>Una caja real (SQLite) conectada al servidor de pruebas por una "red" que se puede cortar.</summary>
public sealed class CajaConectada(CajaPruebas caja, ClienteInterrumpible red) : IAsyncDisposable
{
    public CajaPruebas Caja { get; } = caja;
    public ClienteInterrumpible Red { get; } = red;

    public T Obtener<T>() where T : notnull => Caja.Obtener<T>();

    public Task<ResultadoSincronizacionDto> SincronizarAsync() => Caja.Obtener<IMotorSincronizacion>().SincronizarAhoraAsync(CancellationToken.None);

    public ValueTask DisposeAsync() => Caja.DisposeAsync();
}

/// <summary>Ayudantes de las pruebas de integración: productos y existencias en el servidor, cajas conectadas y registradas.</summary>
public sealed class EntornoIntegracion(ServidorPruebas servidor)
{
    public async Task<(Guid Producto, Guid Almacen)> ProductoAsync(string codigo, decimal precio, decimal cantidad, decimal? costo = null)
    {
        var unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        var listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        var categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First();
        // El almacén principal de la sucursal donde se registran las cajas (la primera).
        var sucursal = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<SucursalDto>>(s => s.ListarSucursalesAsync(CancellationToken.None))).First().Id;
        var almacen = (await servidor.EjecutarAsync<IInventarioService, IReadOnlyList<AlmacenDto>>(s => s.ListarAlmacenesAsync(CancellationToken.None)))
            .Single(a => a.EsPrincipal && a.SucursalId == sucursal).Id;

        var producto = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            codigo, null, $"Producto {codigo}", null, categoria.Id, null, unidades.Single(u => u.Codigo == "UND").Id, TasaItbis.General, 0,
            [], [new PrecioDto(listas.Single(l => l.EsPredeterminada).Id, 0, precio, null)]), CancellationToken.None));
        await servidor.EjecutarAsync<IInventarioService, ResultadoMovimientoDto>(s => s.RegistrarMovimientoAsync(
            new RegistrarMovimientoDto(Guid.CreateVersion7(), producto, almacen, TipoMovimiento.Compra, cantidad, costo ?? precio / 2, "Compra inicial", null,
                DateTimeOffset.UtcNow),
            CancellationToken.None));
        return (producto, almacen);
    }

    public async Task<decimal> ExistenciaServidorAsync(Guid producto, Guid almacen)
    {
        await using var alcance = servidor.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<ConPOSDbContext>();
        return await db.Existencias.Where(e => e.ProductoId == producto && e.AlmacenId == almacen).Select(e => e.Cantidad).SingleAsync();
    }

    public async Task RegistrarAsync(CajaPruebas caja, params ConPOS.Comun.Dominio.Fiscal.TipoComprobanteFiscal[] tipos)
    {
        var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
        var registro = await caja.Obtener<IRegistroCajaService>().RegistrarAsync(servidor.Server.BaseAddress.ToString(), codigo, CancellationToken.None);
        Assert.True(registro.Exitoso, registro.Error);

        // La caja ya no pide secuencias por su cuenta: el administrador le asigna los tramos a mano en el panel.
        // La prueba hace lo mismo desde el servidor para que la caja los baje en su próxima sincronización.
        var configuracion = await caja.Obtener<IAlmacenLocal>().ObtenerConfiguracionAsync(CancellationToken.None);
        await servidor.AsignarSecuenciasInicialesAsync(configuracion!.TerminalId, tipos);
    }

    /// <summary>Caja con su red al servidor de pruebas (sin registrar todavía).</summary>
    public async Task<CajaConectada> CajaAsync(CertificadosPrueba? certificados = null, Action<IServiceCollection>? configurar = null)
    {
        ClienteInterrumpible? red = null;
        var caja = await CajaPruebas.CrearAsync(
            s =>
            {
                s.AddSingleton<IClienteServidor>(p => red = new ClienteInterrumpible(new ClienteServidorHttp(
                    servidor.CreateClient(), p.GetRequiredService<IUbicacionServidor>(), NullLogger<ClienteServidorHttp>.Instance)));
                if (certificados is not null)
                {
                    CajaPruebas.Reemplazar<ConPOS.Comun.Fiscal.Firma.IProveedorCertificados>(s, certificados);
                }

                configurar?.Invoke(s);
            },
            urlServidor: servidor.Server.BaseAddress.ToString());
        caja.Obtener<IClienteServidor>(); // crea la red (singleton)
        return new CajaConectada(caja, red!);
    }

    /// <summary>Caja registrada, sincronizada (catálogo, usuarios, secuencias), con la sesión del administrador y el turno abierto.</summary>
    public async Task<CajaConectada> CajaListaParaVenderAsync(decimal fondo = 0m, Action<IServiceCollection>? configurar = null)
    {
        var caja = await CajaAsync(configurar: configurar);
        await RegistrarAsync(caja.Caja);
        var sincronizacion = await caja.SincronizarAsync();
        Assert.True(sincronizacion.Exitosa, sincronizacion.Mensaje);
        Assert.True((await caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(
            ServidorPruebas.AdminUsuario, ServidorPruebas.AdminContrasena, CancellationToken.None)).Exitoso);
        Assert.True((await caja.Obtener<ITurnoService>().AbrirAsync(fondo, CancellationToken.None)).Exitoso);
        return caja;
    }
}

/// <summary>
/// Cliente real que se puede "desconectar" (<see cref="Caido"/>) para simular la caída del servidor o de la red, o
/// perder la respuesta del envío de operaciones (<see cref="PerderRespuestaDelEnvio"/>): el servidor las procesa pero la
/// caja no se entera, como cuando la conexión se corta a mitad de la sincronización.
/// </summary>
public sealed class ClienteInterrumpible(IClienteServidor real) : IClienteServidor
{
    private const string SinConexion = "No se pudo conectar con el servidor.";

    public bool Caido { get; set; }

    /// <summary>El próximo envío de operaciones llega al servidor pero la respuesta se pierde (una sola vez).</summary>
    public bool PerderRespuestaDelEnvio { get; set; }

    private static Task<ResultadoServidor<T>> Falla<T>() where T : class => Task.FromResult(new ResultadoServidor<T>(null, SinConexion));

    public Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken) =>
        Caido ? Task.FromResult<EstadoServidorResponse?>(null) : real.ObtenerEstadoAsync(cancellationToken);

    public Task<ResultadoServidor<RegistrarTerminalResponse>> RegistrarAsync(Uri servidor, RegistrarTerminalRequest solicitud, CancellationToken cancellationToken) =>
        Caido ? Falla<RegistrarTerminalResponse>() : real.RegistrarAsync(servidor, solicitud, cancellationToken);

    public Task<ResultadoServidor<TokenTerminalResponse>> ObtenerTokenAsync(TokenTerminalRequest solicitud, CancellationToken cancellationToken) =>
        Caido ? Falla<TokenTerminalResponse>() : real.ObtenerTokenAsync(solicitud, cancellationToken);

    public async Task<ResultadoServidor<EnviarOperacionesResponse>> EnviarOperacionesAsync(
        string token, EnviarOperacionesRequest solicitud, CancellationToken cancellationToken)
    {
        if (Caido)
        {
            return await Falla<EnviarOperacionesResponse>();
        }

        var respuesta = await real.EnviarOperacionesAsync(token, solicitud, cancellationToken);
        if (PerderRespuestaDelEnvio)
        {
            PerderRespuestaDelEnvio = false;
            return await Falla<EnviarOperacionesResponse>();
        }

        return respuesta;
    }

    public Task<ResultadoServidor<CambiosResponse<T>>> ObtenerCambiosAsync<T>(string token, string entidad, long desde, int limite, CancellationToken cancellationToken) =>
        Caido ? Falla<CambiosResponse<T>>() : real.ObtenerCambiosAsync<T>(token, entidad, desde, limite, cancellationToken);

    public Task<ResultadoServidor<string>> EnviarLatidoAsync(string token, LatidoRequest latido, CancellationToken cancellationToken) =>
        Caido ? Falla<string>() : real.EnviarLatidoAsync(token, latido, cancellationToken);

    public Task<ResultadoServidor<string>> EnviarCorreoAsync(string token, EnviarCorreoRequest solicitud, CancellationToken cancellationToken) =>
        Caido ? Falla<string>() : real.EnviarCorreoAsync(token, solicitud, cancellationToken);

    public Task<ResultadoServidor<ConfiguracionTerminalResponse>> ObtenerConfiguracionAsync(string token, CancellationToken cancellationToken) =>
        Caido ? Falla<ConfiguracionTerminalResponse>() : real.ObtenerConfiguracionAsync(token, cancellationToken);

    public Task<ResultadoServidor<SecuenciasCajaResponse>> ObtenerSecuenciasAsync(string token, CancellationToken cancellationToken) =>
        Caido ? Falla<SecuenciasCajaResponse>() : real.ObtenerSecuenciasAsync(token, cancellationToken);

    public Task<ResultadoServidor<SolicitarSecuenciaResponse>> SolicitarSecuenciaAsync(string token, SolicitarSecuenciaRequest solicitud, CancellationToken cancellationToken) =>
        Caido ? Falla<SolicitarSecuenciaResponse>() : real.SolicitarSecuenciaAsync(token, solicitud, cancellationToken);

    public Task<ResultadoServidor<EnviarComprobantesResponse>> EnviarComprobantesAsync(string token, EnviarComprobantesRequest solicitud, CancellationToken cancellationToken) =>
        Caido ? Falla<EnviarComprobantesResponse>() : real.EnviarComprobantesAsync(token, solicitud, cancellationToken);

    public Task<ResultadoServidor<EstadosFiscalesResponse>> ConsultarEstadosFiscalesAsync(string token, EstadosFiscalesRequest solicitud, CancellationToken cancellationToken) =>
        Caido ? Falla<EstadosFiscalesResponse>() : real.ConsultarEstadosFiscalesAsync(token, solicitud, cancellationToken);

    public Task<ResultadoServidor<CotizacionConsultaResponse>> ObtenerCotizacionAsync(string token, string numero, CancellationToken cancellationToken) =>
        Caido ? Falla<CotizacionConsultaResponse>() : real.ObtenerCotizacionAsync(token, numero, cancellationToken);

    public Task<ResultadoServidor<VentaDevolucionResponse>> ObtenerVentaParaDevolucionAsync(string token, string encf, CancellationToken cancellationToken) =>
        Caido ? Falla<VentaDevolucionResponse>() : real.ObtenerVentaParaDevolucionAsync(token, encf, cancellationToken);

    public Task<ResultadoServidor<NotaCreditoConsultaResponse>> ObtenerNotaCreditoAsync(string token, string encf, CancellationToken cancellationToken) =>
        Caido ? Falla<NotaCreditoConsultaResponse>() : real.ObtenerNotaCreditoAsync(token, encf, cancellationToken);

    public Task<ResultadoServidor<DevolucionConsultaResponse>> ObtenerDevolucionAsync(string token, string texto, CancellationToken cancellationToken) =>
        Caido ? Falla<DevolucionConsultaResponse>() : real.ObtenerDevolucionAsync(token, texto, cancellationToken);

    public Task<ResultadoServidor<AbonoConsultaResponse>> ObtenerAbonoAsync(string token, string numero, CancellationToken cancellationToken) =>
        Caido ? Falla<AbonoConsultaResponse>() : real.ObtenerAbonoAsync(token, numero, cancellationToken);

    public Task<ResultadoServidor<string>> EnviarRespaldoAsync(string token, string nombre, Stream contenido, CancellationToken cancellationToken) =>
        Caido ? Falla<string>() : real.EnviarRespaldoAsync(token, nombre, contenido, cancellationToken);
}
