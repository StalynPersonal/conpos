using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Fiscal.Comprobantes;

/// <summary>
/// Formato del e-NCF: la letra E, el tipo de comprobante (2 dígitos) y la secuencia (10 dígitos).
/// Ejemplo: E310000000001.
/// </summary>
public static class FormatoENcf
{
    public const int Longitud = 13;
    public const long SecuenciaMaxima = 9_999_999_999;

    public static string Formatear(TipoComprobanteFiscal tipo, long secuencia)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de comprobante no reconocido.");
        }

        if (secuencia is < 1 or > SecuenciaMaxima)
        {
            throw new ArgumentOutOfRangeException(nameof(secuencia), secuencia, "La secuencia debe estar entre 1 y 9999999999.");
        }

        return $"E{(int)tipo:00}{secuencia:D10}";
    }

    public static bool EsValido(string? valor)
    {
        if (valor is not { Length: Longitud } || valor[0] != 'E')
        {
            return false;
        }

        var digitos = valor.AsSpan(1);
        if (digitos.IndexOfAnyExceptInRange('0', '9') >= 0)
        {
            return false;
        }

        var tipo = int.Parse(digitos[..2]);
        var secuencia = long.Parse(digitos[2..]);
        return Enum.IsDefined(typeof(TipoComprobanteFiscal), tipo) && secuencia >= 1;
    }
}
