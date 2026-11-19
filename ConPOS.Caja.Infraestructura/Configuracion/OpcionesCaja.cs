namespace ConPOS.Caja.Infraestructura.Configuracion;

/// <summary>Sección "Caja" de appsettings.json de la caja.</summary>
public sealed class OpcionesCaja
{
    public const string Seccion = "Caja";

    /// <summary>Dirección del servidor en la red local, por ejemplo http://192.168.1.10:5080.</summary>
    public string UrlServidor { get; set; } = "http://localhost:5080";

    /// <summary>Carpeta de versiones publicada por el servidor. Vacía = sin actualizaciones automáticas.</summary>
    public string? UrlActualizaciones { get; set; }

    public int TiempoEsperaSegundos { get; set; } = 5;
}
