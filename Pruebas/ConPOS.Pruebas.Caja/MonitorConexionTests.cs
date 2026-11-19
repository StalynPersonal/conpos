using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Aplicacion.Servicios;

namespace ConPOS.Pruebas.Caja;

public sealed class MonitorConexionTests
{
    [Fact]
    public async Task Verificaciones_simultaneas_hacen_una_sola_consulta()
    {
        var servicio = new ServicioLento();
        var monitor = new MonitorConexion(servicio);

        var primera = monitor.VerificarAsync(CancellationToken.None);
        var segunda = monitor.VerificarAsync(CancellationToken.None);
        servicio.Responder();
        await Task.WhenAll(primera, segunda);

        Assert.Equal(1, servicio.Llamadas);
        Assert.Same(await primera, await segunda);
    }

    [Fact]
    public async Task Guarda_el_ultimo_estado_y_avisa_el_cambio()
    {
        var servicio = new ServicioLento();
        var monitor = new MonitorConexion(servicio);
        var avisos = 0;
        monitor.Cambio += () => avisos++;

        var tarea = monitor.VerificarAsync(CancellationToken.None);
        servicio.Responder();
        var estado = await tarea;

        Assert.Same(estado, monitor.Ultimo);
        Assert.Equal(1, avisos);
    }

    [Fact]
    public async Task Una_verificacion_posterior_vuelve_a_consultar()
    {
        var servicio = new ServicioLento();
        var monitor = new MonitorConexion(servicio);

        var primera = monitor.VerificarAsync(CancellationToken.None);
        servicio.Responder();
        await primera;
        var segunda = monitor.VerificarAsync(CancellationToken.None);
        servicio.Responder();
        await segunda;

        Assert.Equal(2, servicio.Llamadas);
    }

    private sealed class ServicioLento : IEstadoConexionService
    {
        private TaskCompletionSource<EstadoConexionDto> _respuesta = Nueva();

        public int Llamadas { get; private set; }

        public Task<EstadoConexionDto> VerificarAsync(CancellationToken cancellationToken)
        {
            Llamadas++;
            return _respuesta.Task;
        }

        public void Responder()
        {
            var actual = _respuesta;
            _respuesta = Nueva();
            actual.SetResult(new EstadoConexionDto(true, "0.1.0", "0.1.0", false, TimeSpan.Zero, DateTimeOffset.UtcNow));
        }

        private static TaskCompletionSource<EstadoConexionDto> Nueva() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
