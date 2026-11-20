using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Comun;

/// <summary>Validaciones de invariantes del dominio.</summary>
internal static class Guardia
{
    public static string Texto(string? valor, string campo, int maximo)
    {
        var limpio = valor?.Trim();
        if (string.IsNullOrEmpty(limpio))
        {
            throw new DominioException($"{campo} es obligatorio.");
        }

        if (limpio.Length > maximo)
        {
            throw new DominioException($"{campo} no puede tener más de {maximo} caracteres.");
        }

        return limpio;
    }

    public static string? TextoOpcional(string? valor, string campo, int maximo)
    {
        var limpio = valor?.Trim();
        if (string.IsNullOrEmpty(limpio))
        {
            return null;
        }

        return limpio.Length <= maximo
            ? limpio
            : throw new DominioException($"{campo} no puede tener más de {maximo} caracteres.");
    }

    public static Guid Id(Guid valor, string campo) =>
        valor == Guid.Empty ? throw new DominioException($"{campo} es obligatorio.") : valor;
}
