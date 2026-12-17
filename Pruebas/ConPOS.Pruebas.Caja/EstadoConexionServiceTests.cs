using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Caja.Aplicacion.Servicios;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Sistema;

namespace ConPOS.Pruebas.Caja;

public sealed class EstadoConexionServiceTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Sin_servidor_reporta_no_disponible_y_no_exige_actualizar()
    {
        var servicio = Crear(respuesta: null, versionLocal: "0.1.0");

        var estado = await servicio.VerificarAsync(CancellationToken.None);

        Assert.False(estado.ServidorDisponible);
        Assert.False(estado.RequiereActualizacion);
        Assert.Null(estado.VersionServidor);
        Assert.Null(estado.DesfaseReloj);
    }

    [Fact]
    public async Task Exige_actualizar_si_la_caja_es_mas_vieja_que_la_minima()
    {
        var servicio = Crear(Respuesta(versionMinima: "0.2.0", hora: Ahora), versionLocal: "0.1.0");

        var estado = await servicio.VerificarAsync(CancellationToken.None);

        Assert.True(estado.ServidorDisponible);
        Assert.True(estado.RequiereActualizacion);
    }

    [Theory]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("0.3.1", "0.2.0")]
    public async Task No_exige_actualizar_si_la_caja_cumple_la_minima(string versionLocal, string versionMinima)
    {
        var servicio = Crear(Respuesta(versionMinima, Ahora), versionLocal);

        var estado = await servicio.VerificarAsync(CancellationToken.None);

        Assert.False(estado.RequiereActualizacion);
    }

    [Fact]
    public async Task Calcula_el_desfase_del_reloj_respecto_al_servidor()
    {
        var servicio = Crear(Respuesta("0.1.0", hora: Ahora.AddMinutes(-3)), versionLocal: "0.1.0");

        var estado = await servicio.VerificarAsync(CancellationToken.None);

        Assert.Equal(TimeSpan.FromMinutes(3), estado.DesfaseReloj);
        Assert.False(estado.RelojDesfasado(TimeSpan.FromMinutes(5)));
        Assert.True(estado.RelojDesfasado(TimeSpan.FromMinutes(2)));
    }

    private static EstadoServidorResponse Respuesta(string versionMinima, DateTimeOffset hora) =>
        new("0.2.0", versionMinima, hora, "Pruebas");

    private static EstadoConexionService Crear(EstadoServidorResponse? respuesta, string versionLocal) =>
        new(new ClienteFalso(respuesta), new InformacionFalsa(versionLocal), new ParametrosFalsos(), new RelojFijo(Ahora));

    private sealed class ParametrosFalsos : IParametrosLocales
    {
        public Task<ConPOS.Caja.Aplicacion.Dtos.ParametrosCajaDto> ObtenerAsync(CancellationToken cancellationToken) =>
            Task.FromResult(ConPOS.Caja.Aplicacion.Dtos.ParametrosCajaDto.Predeterminados);

        public Task GuardarAsync(ConPOS.Caja.Aplicacion.Dtos.ParametrosCajaDto parametros, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RegistrarDesfaseAsync(TimeSpan desfase, DateTimeOffset medidoEn, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task AplicarDelServidorAsync(
            decimal toleranciaCierre, bool permitirExistenciaNegativa, bool precioIncluyeItbis, bool mostrarEsperadoCierre,
            ConPOS.Comun.Dominio.Clientes.ProgramaPuntos? puntos, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class ClienteFalso(EstadoServidorResponse? respuesta) : IClienteServidor
    {
        public Task<EstadoServidorResponse?> ObtenerEstadoAsync(CancellationToken cancellationToken) => Task.FromResult(respuesta);

        public Task<ResultadoServidor<RegistrarTerminalResponse>> RegistrarAsync(
            Uri servidor, RegistrarTerminalRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<TokenTerminalResponse>> ObtenerTokenAsync(
            TokenTerminalRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<EnviarOperacionesResponse>> EnviarOperacionesAsync(string token, EnviarOperacionesRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<CambiosResponse<T>>> ObtenerCambiosAsync<T>(string token, string entidad, long desde, int limite, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<string>> EnviarLatidoAsync(string token, LatidoRequest latido, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Terminales.ConfiguracionTerminalResponse>> ObtenerConfiguracionAsync(
            string token, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<string>> EnviarCorreoAsync(string token, EnviarCorreoRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SecuenciasCajaResponse>> ObtenerSecuenciasAsync(string token, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Secuencias.SolicitarSecuenciaResponse>> SolicitarSecuenciaAsync(
            string token, ConPOS.Comun.Contratos.Secuencias.SolicitarSecuenciaRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EnviarComprobantesResponse>> EnviarComprobantesAsync(
            string token, ConPOS.Comun.Contratos.Fiscal.EnviarComprobantesRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Fiscal.EstadosFiscalesResponse>> ConsultarEstadosFiscalesAsync(
            string token, ConPOS.Comun.Contratos.Fiscal.EstadosFiscalesRequest solicitud, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.CotizacionConsultaResponse>> ObtenerCotizacionAsync(
            string token, string numero, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.VentaDevolucionResponse>> ObtenerVentaParaDevolucionAsync(
            string token, string encf, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.NotaCreditoConsultaResponse>> ObtenerNotaCreditoAsync(
            string token, string encf, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.DevolucionConsultaResponse>> ObtenerDevolucionAsync(
            string token, string texto, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<ConPOS.Comun.Contratos.Sincronizacion.AbonoConsultaResponse>> ObtenerAbonoAsync(
            string token, string numero, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ResultadoServidor<string>> EnviarRespaldoAsync(string token, string nombre, Stream contenido, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class InformacionFalsa(string version) : IInformacionCaja
    {
        public string VersionLocal => version;

        public long? DiscoLibreMb => null;
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }
}
