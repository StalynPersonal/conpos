using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Respaldos;

/// <summary>
/// Respaldo automático de la base del servidor (flujo 3.23): un pg_dump diario a la hora indicada, copiado a una
/// segunda carpeta (otro disco, una unidad de red o una memoria USB) y conservado los días indicados.
/// </summary>
public sealed class ConfiguracionRespaldo : EntidadAuditable
{
    /// <summary>Si falló, se reintenta pasado este tiempo (el mismo día).</summary>
    public static readonly TimeSpan EsperaReintento = TimeSpan.FromHours(1);

    public ConfiguracionRespaldo()
    {
        Activo = true;
        Hora = new TimeOnly(23, 0);
        DiasRetencion = 30;
    }

    public bool Activo { get; private set; }

    /// <summary>Hora dominicana a partir de la cual se hace el respaldo del día.</summary>
    public TimeOnly Hora { get; private set; }

    /// <summary>Carpeta del respaldo; vacía = C:\ProgramData\ConPOS\Servidor\respaldos.</summary>
    public string? CarpetaPrincipal { get; private set; }

    /// <summary>Copia en otro disco o fuera del equipo. Recomendada: si el disco del servidor falla, el respaldo sobrevive.</summary>
    public string? CarpetaSecundaria { get; private set; }

    public int DiasRetencion { get; private set; }

    public DateTimeOffset? UltimoIntento { get; private set; }
    public DateTimeOffset? UltimoExitoso { get; private set; }
    public string? UltimoArchivo { get; private set; }
    public string? UltimoError { get; private set; }

    public void Actualizar(bool activo, TimeOnly hora, string? carpetaPrincipal, string? carpetaSecundaria, int diasRetencion)
    {
        if (diasRetencion is < 1 or > 365)
        {
            throw new DominioException("Los días que se conservan los respaldos deben estar entre 1 y 365.");
        }

        var principal = Carpeta(carpetaPrincipal, "La carpeta del respaldo");
        var secundaria = Carpeta(carpetaSecundaria, "La carpeta de la copia");
        if (principal is not null && secundaria is not null && string.Equals(principal.TrimEnd('\\'), secundaria.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            throw new DominioException("La copia debe ir a otra carpeta (idealmente en otro disco).");
        }

        Activo = activo;
        Hora = hora;
        CarpetaPrincipal = principal;
        CarpetaSecundaria = secundaria;
        DiasRetencion = diasRetencion;
    }

    /// <summary>Le toca el respaldo del día: ya pasó la hora, hoy no hubo uno exitoso y no se intentó hace menos de una hora.</summary>
    public bool Corresponde(DateTimeOffset ahora)
    {
        if (!Activo)
        {
            return false;
        }

        var local = ahora.ToOffset(HoraDominicana.Desfase);
        if (TimeOnly.FromDateTime(local.DateTime) < Hora)
        {
            return false;
        }

        var hoy = DateOnly.FromDateTime(local.DateTime);
        if (UltimoExitoso is { } exitoso && HoraDominicana.Fecha(exitoso) == hoy)
        {
            return false;
        }

        return UltimoIntento is not { } intento || ahora - intento >= EsperaReintento;
    }

    public void RegistrarExito(DateTimeOffset ahora, string archivo)
    {
        UltimoIntento = ahora;
        UltimoExitoso = ahora;
        UltimoArchivo = archivo;
        UltimoError = null;
    }

    public void RegistrarFallo(DateTimeOffset ahora, string error)
    {
        UltimoIntento = ahora;
        UltimoError = error.Length > 1000 ? error[..1000] : error;
    }

    private static string? Carpeta(string? carpeta, string campo)
    {
        if (string.IsNullOrWhiteSpace(carpeta))
        {
            return null;
        }

        var limpia = carpeta.Trim();
        if (!Path.IsPathFullyQualified(limpia))
        {
            throw new DominioException($"{campo} debe ser una ruta completa (por ejemplo D:\\Respaldos o \\\\servidor\\respaldos).");
        }

        return Guardia.Texto(limpia, campo, 260);
    }
}
