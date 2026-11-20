namespace ConPOS.Comun.Contratos;

/// <summary>Rutas de la API que usan el servidor y las cajas.</summary>
public static class RutasApi
{
    public const string Sistema = "/api/sistema";
    public const string EstadoSistema = Sistema + "/estado";

    public const string Terminales = "/api/terminales";
    public const string RegistrarTerminal = Terminales + "/registrar";
    public const string TokenTerminal = Terminales + "/token";
    public const string ConfiguracionTerminal = Terminales + "/configuracion";
}
