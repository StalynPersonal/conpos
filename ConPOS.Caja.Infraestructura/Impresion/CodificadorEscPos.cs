using System.Text;
using ConPOS.Caja.Aplicacion.Dtos;

namespace ConPOS.Caja.Infraestructura.Impresion;

/// <summary>
/// Convierte un documento de texto en comandos ESC/POS (estándar de impresoras térmicas Epson y compatibles).
/// Usa la página de códigos PC850 para que salgan las tildes y la ñ.
/// </summary>
public static class CodificadorEscPos
{
    private const byte Esc = 0x1B;
    private const byte Gs = 0x1D;

    /// <summary>Margen izquierdo del ticket en puntos (GS L): separa el texto del borde del papel.</summary>
    private const int MargenIzquierdo = 24;

    /// <summary>Tamaño del módulo del QR nativo, en puntos (más chico = QR más pequeño). Antes era 5.</summary>
    private const byte ModuloQr = 4;

    /// <summary>ESC p 0 25 250: pulso al pin 2 del conector de la gaveta.</summary>
    public static readonly byte[] PulsoGaveta = [Esc, (byte)'p', 0, 25, 250];

    private static readonly Encoding Pc850 = CrearCodificacion();

    public static byte[] Codificar(DocumentoTexto documento, bool abrirGaveta)
    {
        using var salida = new MemoryStream();
        Escribir(salida, Esc, (byte)'@');        // Inicializar
        Escribir(salida, Esc, (byte)'t', 2);     // Página de códigos PC850

        if (abrirGaveta)
        {
            salida.Write(PulsoGaveta);
        }

        Escribir(salida, Gs, (byte)'L', (byte)(MargenIzquierdo % 256), (byte)(MargenIzquierdo / 256));   // Margen izquierdo

        foreach (var linea in documento.Lineas)
        {
            Escribir(salida, Esc, (byte)'E', (byte)(linea.Negrita ? 1 : 0));
            Escribir(salida, Gs, (byte)'!', (byte)(linea.Grande ? 0x11 : 0x00));
            salida.Write(Pc850.GetBytes(linea.Texto.TrimEnd()));
            salida.WriteByte(0x0A);
        }

        Escribir(salida, Esc, (byte)'E', 0);
        Escribir(salida, Gs, (byte)'!', 0);
        if (documento.CodigoBarras is { Length: > 0 } barras)
        {
            EscribirCodigoBarras(salida, barras);
        }

        if (documento.CodigoQr is { Length: > 0 } qr)
        {
            EscribirQr(salida, qr);
        }

        Escribir(salida, Esc, (byte)'d', 4);     // Avanzar 4 líneas
        Escribir(salida, Gs, (byte)'V', 66, 0);  // Corte parcial
        return salida.ToArray();
    }

    /// <summary>Código QR nativo de la impresora (GS ( k: modelo 2, módulo 5, corrección M), centrado.</summary>
    public static void EscribirQr(Stream salida, string texto)
    {
        var datos = Encoding.ASCII.GetBytes(texto);
        var largo = datos.Length + 3;
        Escribir(salida, Esc, (byte)'a', 1);                                           // Centrar
        Escribir(salida, Gs, (byte)'(', (byte)'k', 4, 0, 49, 65, 50, 0);               // Modelo 2
        Escribir(salida, Gs, (byte)'(', (byte)'k', 3, 0, 49, 67, ModuloQr);            // Tamaño del módulo
        Escribir(salida, Gs, (byte)'(', (byte)'k', 3, 0, 49, 69, 49);                  // Corrección de errores M
        Escribir(salida, Gs, (byte)'(', (byte)'k', (byte)(largo % 256), (byte)(largo / 256), 49, 80, 48);
        salida.Write(datos);                                                          // Datos del QR
        Escribir(salida, Gs, (byte)'(', (byte)'k', 3, 0, 49, 81, 48);                  // Imprimir
        salida.WriteByte(0x0A);
        Escribir(salida, Esc, (byte)'a', 0);                                           // Alinear a la izquierda
    }

    /// <summary>Código de barras Code 128 nativo (GS k, juego B), centrado, con el número legible debajo.</summary>
    public static void EscribirCodigoBarras(Stream salida, string texto)
    {
        // El juego B abarca ASCII 32..126; lo demás se reemplaza para no cortar el código.
        var limpio = new string(texto.Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray());
        var datos = Encoding.ASCII.GetBytes("{B" + limpio);   // {B = seleccionar juego B

        Escribir(salida, Esc, (byte)'a', 1);                  // Centrar
        Escribir(salida, Gs, (byte)'h', 60);                  // Alto de las barras (puntos)
        Escribir(salida, Gs, (byte)'w', 2);                   // Ancho del módulo
        Escribir(salida, Gs, (byte)'H', 2);                   // Número legible debajo
        Escribir(salida, Gs, (byte)'f', 0);                   // Fuente A para el número
        Escribir(salida, Gs, (byte)'k', 73, (byte)datos.Length);
        salida.Write(datos);
        salida.WriteByte(0x0A);
        Escribir(salida, Esc, (byte)'a', 0);                  // Alinear a la izquierda
    }

    public static byte[] SoloGaveta()
    {
        using var salida = new MemoryStream();
        Escribir(salida, Esc, (byte)'@');
        salida.Write(PulsoGaveta);
        return salida.ToArray();
    }

    public static Encoding Codificacion => Pc850;

    private static void Escribir(Stream salida, params byte[] bytes) => salida.Write(bytes);

    private static Encoding CrearCodificacion()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(850, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
    }
}
