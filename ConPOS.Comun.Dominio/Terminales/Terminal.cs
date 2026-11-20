using System.Security.Cryptography;
using System.Text;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Terminales;

public enum EstadoTerminal
{
    Activa = 1,
    DadaDeBaja = 2,
}

/// <summary>Caja registrada. El Id es el UUID que genera la propia caja al registrarse.</summary>
public sealed class Terminal : EntidadAuditable
{
    private Terminal() { }

    public Terminal(Guid id, int numero, Guid sucursalId, string nombreEquipo, string versionApp, string secreto, DateTimeOffset ahora)
        : base(id)
    {
        if (numero < 1)
        {
            throw new DominioException("El número de caja debe ser mayor que cero.");
        }

        Numero = numero;
        SucursalId = Guardia.Id(sucursalId, "La sucursal");
        NombreEquipo = Guardia.Texto(nombreEquipo, "El nombre del equipo", 100);
        VersionApp = Guardia.Texto(versionApp, "La versión", 30);
        HashSecreto = CalcularHash(secreto);
        Estado = EstadoTerminal.Activa;
        RegistradaEn = ahora;
        UltimaConexion = ahora;
    }

    public int Numero { get; private set; }
    public Guid SucursalId { get; private set; }
    public string NombreEquipo { get; private set; } = string.Empty;
    public string VersionApp { get; private set; } = string.Empty;
    public string HashSecreto { get; private set; } = string.Empty;
    public EstadoTerminal Estado { get; private set; }
    public DateTimeOffset RegistradaEn { get; private set; }
    public DateTimeOffset? UltimaConexion { get; private set; }

    public bool EstaActiva => Estado == EstadoTerminal.Activa;

    public bool VerificarSecreto(string? secreto) =>
        EstaActiva
        && !string.IsNullOrEmpty(secreto)
        && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(CalcularHash(secreto)),
            Encoding.ASCII.GetBytes(HashSecreto));

    public void RegistrarConexion(string versionApp, DateTimeOffset ahora)
    {
        VersionApp = Guardia.Texto(versionApp, "La versión", 30);
        UltimaConexion = ahora;
    }

    public void DarDeBaja() => Estado = EstadoTerminal.DadaDeBaja;

    /// <summary>Secreto aleatorio de 256 bits que la caja guarda protegido.</summary>
    public static string GenerarSecreto() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static string CalcularHash(string secreto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secreto)));
}
