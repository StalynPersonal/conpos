using System.Security.Cryptography;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Terminales;

/// <summary>Código de un solo uso que el administrador entrega para registrar una caja nueva.</summary>
public sealed class CodigoRegistro : BaseEntity
{
    // Sin 0/O ni 1/I/L para evitar confusiones al dictarlo.
    private const string Alfabeto = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private CodigoRegistro() { }

    private CodigoRegistro(string codigo, Guid sucursalId, int numeroEnSucursal, string generadoPor, DateTimeOffset creadoEn, DateTimeOffset expiraEn)
    {
        Codigo = codigo;
        SucursalId = sucursalId;
        NumeroEnSucursal = numeroEnSucursal;
        GeneradoPor = generadoPor;
        CreadoEn = creadoEn;
        ExpiraEn = expiraEn;
    }

    public string Codigo { get; private set; } = string.Empty;
    public Guid SucursalId { get; private set; }

    /// <summary>Número de caja elegido para esta sucursal (viaja en el código: la caja se registra con él).</summary>
    public int NumeroEnSucursal { get; private set; }

    /// <summary>Usuario del panel que generó el código (la caja se registra sola, así que este es su "creador").</summary>
    public string GeneradoPor { get; private set; } = string.Empty;

    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset ExpiraEn { get; private set; }
    public DateTimeOffset? UsadoEn { get; private set; }
    public Guid? TerminalId { get; private set; }

    public static CodigoRegistro Generar(Guid sucursalId, int numeroEnSucursal, string generadoPor, DateTimeOffset ahora, TimeSpan vigencia)
    {
        Guardia.Id(sucursalId, "La sucursal");
        if (numeroEnSucursal < 1)
        {
            throw new DominioException("El número de caja debe ser mayor que cero.");
        }

        var caracteres = RandomNumberGenerator.GetItems<char>(Alfabeto, 8);
        var codigo = $"{new string(caracteres, 0, 4)}-{new string(caracteres, 4, 4)}";
        return new CodigoRegistro(codigo, sucursalId, numeroEnSucursal, generadoPor ?? string.Empty, ahora, ahora + vigencia);
    }

    public static string Normalizar(string? codigo)
    {
        var limpio = new string((codigo ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return limpio.Length == 8 ? $"{limpio[..4]}-{limpio[4..]}" : limpio;
    }

    public bool EstaVigente(DateTimeOffset ahora) => UsadoEn is null && ahora < ExpiraEn;

    /// <summary>Lanza DominioException si el código ya se usó o está vencido.</summary>
    public void ValidarUso(DateTimeOffset ahora)
    {
        if (UsadoEn is not null)
        {
            throw new DominioException("El código de registro ya fue usado.");
        }

        if (ahora >= ExpiraEn)
        {
            throw new DominioException("El código de registro está vencido. Genere uno nuevo.");
        }
    }

    public void Usar(Guid terminalId, DateTimeOffset ahora)
    {
        ValidarUso(ahora);
        UsadoEn = ahora;
        TerminalId = terminalId;
    }
}
