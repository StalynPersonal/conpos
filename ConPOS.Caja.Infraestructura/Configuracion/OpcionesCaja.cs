namespace ConPOS.Caja.Infraestructura.Configuracion;

/// <summary>Sección "Caja" de appsettings.json de la caja.</summary>
public sealed class OpcionesCaja
{
    public const string Seccion = "Caja";

    /// <summary>Dirección sugerida del servidor. Al registrar la caja se guarda la que escriba el usuario.</summary>
    public string UrlServidor { get; set; } = "http://localhost:5080";

    /// <summary>Carpeta de versiones publicada por el servidor. Vacía = sin actualizaciones automáticas.</summary>
    public string? UrlActualizaciones { get; set; }

    public int TiempoEsperaSegundos { get; set; } = 5;

    /// <summary>Cada cuánto sincroniza con el servidor (si falla, espera más cada vez, hasta 5 minutos).</summary>
    public int IntervaloSincronizacionSegundos { get; set; } = 60;

    /// <summary>Base de datos local. Por defecto: C:\ProgramData\ConPOS\Caja\datos\caja.db</summary>
    public string? RutaBaseDatos { get; set; }

    public string RutaBaseDatosEfectiva => string.IsNullOrWhiteSpace(RutaBaseDatos)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ConPOS", "Caja", "datos", "caja.db")
        : RutaBaseDatos;
}
