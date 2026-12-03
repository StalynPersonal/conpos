namespace ConPOS.Comun.Reportes;

/// <summary>
/// Codificador de código de barras <b>Code 128</b> (juego B), sin librerías de terceros. Devuelve los módulos
/// (barra/espacio) listos para dibujarse con rectángulos en PDF o en GDI. En la impresora térmica no se usa:
/// ahí se manda el Code 128 nativo (GS k). Pensado para el número interno del documento (letras, dígitos y "-").
/// </summary>
public static class Codigo128
{
    // Patrones oficiales de Code 128 (índices 0..106). Cada uno son anchos alternando barra/espacio desde barra.
    private static readonly string[] Patrones =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    private const int InicioB = 104;
    private const int Parada = 106;

    /// <summary>
    /// Módulos del código de barras de <paramref name="texto"/>: cada posición es un módulo; true = barra (negro),
    /// false = espacio (blanco). Empieza y termina en barra. La zona muda (margen en blanco) la pone quien dibuja.
    /// </summary>
    public static bool[] Modulos(string texto)
    {
        var valores = new List<int> { InicioB };
        var suma = (long)InicioB;
        var posicion = 1;
        foreach (var c in texto)
        {
            // Juego B: ASCII 32..126 → valor 0..94. Lo que no entra se reemplaza por '?'.
            var valor = c is >= ' ' and <= '~' ? c - ' ' : '?' - ' ';
            valores.Add(valor);
            suma += (long)posicion * valor;
            posicion++;
        }

        valores.Add((int)(suma % 103)); // dígito de control
        valores.Add(Parada);

        var modulos = new List<bool>(valores.Count * 11 + 2);
        foreach (var valor in valores)
        {
            var patron = Patrones[valor];
            var barra = true; // cada patrón arranca en barra
            foreach (var ancho in patron)
            {
                var n = ancho - '0';
                for (var i = 0; i < n; i++)
                {
                    modulos.Add(barra);
                }

                barra = !barra;
            }
        }

        return [.. modulos];
    }
}
