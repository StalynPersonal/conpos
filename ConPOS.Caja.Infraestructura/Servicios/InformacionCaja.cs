using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Infraestructura.Servicios;

internal sealed class InformacionCaja : IInformacionCaja
{
    public string VersionLocal { get; } = typeof(InformacionCaja).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
