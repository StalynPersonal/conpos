namespace ConPOS.Comun.Dominio.Fiscal;

/// <summary>
/// Número de comprobante fiscal electrónico (e-NCF): la letra E, el tipo (2 dígitos) y la secuencia
/// (10 dígitos). Ejemplo: E320000000001.
/// </summary>
public static class NumeroENcf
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

    /// <summary>Separa un e-NCF en tipo y secuencia. Devuelve false si el formato no es válido.</summary>
    public static bool TryLeer(string? valor, out TipoComprobanteFiscal tipo, out long secuencia)
    {
        tipo = default;
        secuencia = 0;
        if (valor is not { Length: Longitud } || valor[0] != 'E')
        {
            return false;
        }

        var digitos = valor.AsSpan(1);
        if (digitos.IndexOfAnyExceptInRange('0', '9') >= 0)
        {
            return false;
        }

        var codigo = int.Parse(digitos[..2]);
        var numero = long.Parse(digitos[2..]);
        if (!Enum.IsDefined(typeof(TipoComprobanteFiscal), codigo) || numero < 1)
        {
            return false;
        }

        tipo = (TipoComprobanteFiscal)codigo;
        secuencia = numero;
        return true;
    }
}
