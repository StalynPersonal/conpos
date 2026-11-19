using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.Options;

namespace ConPOS.Servidor.Infraestructura.Servicios;

internal sealed class InformacionSistema(IOptions<OpcionesSistema> opciones) : IInformacionSistema
{
    public string Version { get; } = typeof(InformacionSistema).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    public string VersionMinimaCaja => opciones.Value.VersionMinimaCaja;
    public string Ambiente => opciones.Value.Ambiente;
}
