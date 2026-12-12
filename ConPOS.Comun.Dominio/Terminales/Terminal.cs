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

/// <summary>Un número de caja usado en una sucursal, con su estado (para ofrecer números disponibles al registrar).</summary>
public readonly record struct NumeroCajaEnSucursal(int Numero, EstadoTerminal Estado);

/// <summary>Cómo se ve el POS de esta caja: la pantalla clásica (búsqueda) o la táctil (cuadrícula con imágenes).</summary>
public enum ModoPos
{
    Clasico = 1,
    Tactil = 2,
}

/// <summary>Caja registrada. El Id es el UUID que genera la propia caja al registrarse.</summary>
public sealed class Terminal : EntidadAuditable
{
    private Terminal() { }

    public Terminal(Guid id, int numero, int numeroEnSucursal, Guid sucursalId, string nombreEquipo, string versionApp, string secreto, DateTimeOffset ahora, string? registradaPor = null)
        : base(id)
    {
        if (numero < 1 || numeroEnSucursal < 1)
        {
            throw new DominioException("El número de caja debe ser mayor que cero.");
        }

        Numero = numero;
        NumeroEnSucursal = numeroEnSucursal;
        SucursalId = Guardia.Id(sucursalId, "La sucursal");
        NombreEquipo = Guardia.Texto(nombreEquipo, "El nombre del equipo", 100);
        VersionApp = Guardia.Texto(versionApp, "La versión", 30);
        HashSecreto = CalcularHash(secreto);
        Estado = EstadoTerminal.Activa;
        RegistradaEn = ahora;
        RegistradaPor = registradaPor;
        UltimaConexion = ahora;
    }

    /// <summary>Número único de la caja en toda la empresa (identidad interna: respaldos, reportes).</summary>
    public int Numero { get; private set; }

    /// <summary>Número de la caja dentro de su sucursal (cada sucursal tiene su Caja 1). Encabeza el número de factura.</summary>
    public int NumeroEnSucursal { get; private set; }

    /// <summary>Prefijo de los números de documentos de esta caja: código de sucursal + número de caja (p. ej. 0101).</summary>
    public string CodigoCaja(string sucursalCodigo) => $"{sucursalCodigo}{NumeroEnSucursal:D2}";

    public Guid SucursalId { get; private set; }
    public string NombreEquipo { get; private set; } = string.Empty;
    public string VersionApp { get; private set; } = string.Empty;
    public string HashSecreto { get; private set; } = string.Empty;
    public EstadoTerminal Estado { get; private set; }

    /// <summary>Modo del POS de esta caja (lo fija el panel). Baja a la caja con su configuración.</summary>
    public ModoPos ModoPos { get; private set; } = ModoPos.Clasico;

    public DateTimeOffset RegistradaEn { get; private set; }

    /// <summary>Usuario del panel que generó el código con el que se registró esta caja (su "creador").</summary>
    public string? RegistradaPor { get; private set; }

    public DateTimeOffset? UltimaConexion { get; private set; }

    // ---- Sincronización: los actualizan el latido y la recepción de operaciones ----
    public DateTimeOffset? UltimaSincronizacion { get; private set; }
    public int OperacionesPendientes { get; private set; }
    public int? DesfaseRelojSegundos { get; private set; }
    public long? DiscoLibreMb { get; private set; }

    /// <summary>Último consecutivo de operación recibido de la caja (outbox).</summary>
    public long UltimaSecuencia { get; private set; }

    /// <summary>Llegó una operación con el consecutivo salteado: puede faltar algo de esa caja.</summary>
    public bool HayHuecoSecuencia { get; private set; }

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

    /// <summary>Vuelve a activar una caja dada de baja por error (mismo equipo, mismo UUID). No cambia su número ni su secreto.</summary>
    public void Reactivar()
    {
        if (EstaActiva)
        {
            throw new DominioException("La caja ya está activa.");
        }

        Estado = EstadoTerminal.Activa;
    }

    /// <summary>Cambia el modo del POS de esta caja (la caja lo recibe en su próxima sincronización).</summary>
    public void CambiarModoPos(ModoPos modo) => ModoPos = modo;

    /// <summary>Latido de la caja al terminar una sincronización.</summary>
    public void RegistrarLatido(string versionApp, int pendientes, DateTimeOffset horaCaja, long? discoLibreMb, DateTimeOffset ahora)
    {
        VersionApp = Guardia.Texto(versionApp, "La versión", 30);
        OperacionesPendientes = Math.Max(0, pendientes);
        DesfaseRelojSegundos = (int)Math.Round((horaCaja - ahora).TotalSeconds);
        DiscoLibreMb = discoLibreMb;
        UltimaConexion = ahora;
        UltimaSincronizacion = ahora;
    }

    /// <summary>Lleva el último consecutivo recibido y marca si llegó uno salteado.</summary>
    public void RegistrarSecuencia(long secuencia)
    {
        if (secuencia > UltimaSecuencia + 1)
        {
            HayHuecoSecuencia = true;
        }

        UltimaSecuencia = Math.Max(UltimaSecuencia, secuencia);
    }

    /// <summary>Secreto aleatorio de 256 bits que la caja guarda protegido.</summary>
    public static string GenerarSecreto() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static string CalcularHash(string secreto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secreto)));
}
