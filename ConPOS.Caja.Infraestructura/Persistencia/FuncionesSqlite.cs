using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// Funciones propias que la caja registra en cada conexión de SQLite. SQLite solo ignora mayúsculas en letras sin tilde:
/// <see cref="Plano"/> compara en minúsculas, sin tildes y con la ñ como n ("Piña" = "pina", "ÁNGULO" = "angulo").
/// </summary>
public static class FuncionesSqlite
{
    public const string NombrePlano = "conpos_plano";

    /// <summary>Texto en minúsculas sin marcas diacríticas. En consultas LINQ se traduce a la función de SQLite.</summary>
    public static string Plano(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        var descompuesto = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var resultado = new StringBuilder(descompuesto.Length);
        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                resultado.Append(c);
            }
        }

        return resultado.ToString().Normalize(NormalizationForm.FormC);
    }
}

/// <summary>Registra <see cref="FuncionesSqlite"/> al abrir cada conexión.</summary>
internal sealed class FuncionesSqliteInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Registrar(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Registrar(connection);
        return Task.CompletedTask;
    }

    private static void Registrar(DbConnection connection)
    {
        if (connection is SqliteConnection sqlite)
        {
            sqlite.CreateFunction<string?, string>(FuncionesSqlite.NombrePlano, FuncionesSqlite.Plano, isDeterministic: true);
        }
    }
}
