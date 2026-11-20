using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Configuracion;
using Microsoft.Extensions.Options;

namespace ConPOS.Caja.Infraestructura.Servicios;

internal sealed class InformacionCaja(IOptions<OpcionesCaja> opciones) : IInformacionCaja
{
    public string VersionLocal { get; } = typeof(InformacionCaja).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public long? DiscoLibreMb
    {
        get
        {
            try
            {
                var raiz = Path.GetPathRoot(Path.GetFullPath(opciones.Value.RutaBaseDatosEfectiva));
                return raiz is null ? null : new DriveInfo(raiz).AvailableFreeSpace / (1024 * 1024);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return null;
            }
        }
    }
}
