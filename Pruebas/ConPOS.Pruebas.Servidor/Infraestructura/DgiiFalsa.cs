using System.Collections.Concurrent;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Infraestructura;

/// <summary>DGII simulada: las pruebas nunca llaman a los servicios reales. Se configura qué responde.</summary>
public sealed class DgiiFalsa : IFiscalGateway
{
    public ConcurrentQueue<(string Operacion, string ENcf, string Xml)> Llamadas { get; } = new();

    /// <summary>Sin internet: todas las llamadas fallan por comunicación.</summary>
    public bool SinRed { get; set; }

    /// <summary>Resultado de consultar un TrackId (por defecto, aceptado).</summary>
    public Func<string, RespuestaDgii> Consulta { get; set; } = _ => new RespuestaDgii(true, EstadoFiscal.Aceptado, null, null);

    /// <summary>Resultado de enviar un resumen RFCE (por defecto, aceptado).</summary>
    public Func<string, RespuestaDgii> Resumen { get; set; } = _ => new RespuestaDgii(true, EstadoFiscal.Aceptado, null, null);

    public void Reiniciar()
    {
        Llamadas.Clear();
        SinRed = false;
        Consulta = _ => new RespuestaDgii(true, EstadoFiscal.Aceptado, null, null);
        Resumen = _ => new RespuestaDgii(true, EstadoFiscal.Aceptado, null, null);
    }

    public Task<RespuestaDgii> EnviarEcfAsync(AmbienteDgii ambiente, string huella, string rncEmisor, string encf, string xml, CancellationToken ct)
    {
        Llamadas.Enqueue(("ECF", encf, xml));
        return Task.FromResult(SinRed ? RespuestaDgii.SinComunicacion("Sin internet (prueba).") : new RespuestaDgii(true, null, $"TRK-{encf}", null));
    }

    public Task<RespuestaDgii> EnviarResumenAsync(AmbienteDgii ambiente, string huella, string rncEmisor, string encf, string xmlResumen, CancellationToken ct)
    {
        Llamadas.Enqueue(("RFCE", encf, xmlResumen));
        return Task.FromResult(SinRed ? RespuestaDgii.SinComunicacion("Sin internet (prueba).") : Resumen(encf));
    }

    public Task<RespuestaDgii> ConsultarAsync(AmbienteDgii ambiente, string huella, string trackId, CancellationToken ct)
    {
        Llamadas.Enqueue(("CONSULTA", trackId, string.Empty));
        return Task.FromResult(SinRed ? RespuestaDgii.SinComunicacion("Sin internet (prueba).") : Consulta(trackId));
    }

    public Task<RespuestaDgii> AnularAsync(AmbienteDgii ambiente, string huella, string rncEmisor, string xmlAnecf, CancellationToken ct)
    {
        Llamadas.Enqueue(("ANECF", string.Empty, xmlAnecf));
        return Task.FromResult(SinRed ? RespuestaDgii.SinComunicacion("Sin internet (prueba).") : new RespuestaDgii(true, EstadoFiscal.Aceptado, null, null));
    }
}
