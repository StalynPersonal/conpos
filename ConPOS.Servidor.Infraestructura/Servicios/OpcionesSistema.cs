namespace ConPOS.Servidor.Infraestructura.Servicios;

/// <summary>Sección "Sistema" de appsettings.json.</summary>
public sealed class OpcionesSistema
{
    public const string Seccion = "Sistema";

    public string VersionMinimaCaja { get; set; } = "0.1.0";
    public string Ambiente { get; set; } = "Desarrollo";
}
