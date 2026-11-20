using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Fiscal.Comprobantes;

/// <summary>
/// Formato del e-NCF: la letra E, el tipo de comprobante (2 dígitos) y la secuencia (10 dígitos).
/// Ejemplo: E310000000001. La regla vive en el dominio (<see cref="NumeroENcf"/>) porque también la
/// usan la caja al vender y el servidor al recibir la venta.
/// </summary>
public static class FormatoENcf
{
    public const int Longitud = NumeroENcf.Longitud;
    public const long SecuenciaMaxima = NumeroENcf.SecuenciaMaxima;

    public static string Formatear(TipoComprobanteFiscal tipo, long secuencia) => NumeroENcf.Formatear(tipo, secuencia);

    public static bool EsValido(string? valor) => NumeroENcf.TryLeer(valor, out _, out _);
}
