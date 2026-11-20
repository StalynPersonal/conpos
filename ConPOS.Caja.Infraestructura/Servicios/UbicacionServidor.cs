using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Configuracion;
using Microsoft.Extensions.Options;

namespace ConPOS.Caja.Infraestructura.Servicios;

internal sealed class UbicacionServidor(IOptions<OpcionesCaja> opciones) : IUbicacionServidor
{
    private Uri? _url = Uri.TryCreate(opciones.Value.UrlServidor, UriKind.Absolute, out var url) ? url : null;

    public Uri? Url => _url;

    public void Establecer(Uri url) => _url = url;
}
