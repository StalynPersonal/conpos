using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Infraestructura.Servicios;

/// <summary>
/// Redimensiona con GDI+ (System.Drawing), igual que la impresión de la caja. El servidor es un servicio de Windows,
/// así que GDI+ está siempre disponible. La salida es JPEG de calidad 82: un producto a 400 px queda muy por debajo
/// del tope de la imagen, y baja rápido a las cajas.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ProcesadorImagenGdi : IProcesadorImagen
{
    public ImagenProcesada Redimensionar(byte[] original, int ladoMaximo)
    {
        if (original is null || original.Length == 0)
        {
            throw new DominioException("La imagen no puede estar vacía.");
        }

        Image imagen;
        try
        {
            imagen = Image.FromStream(new MemoryStream(original));
        }
        catch (Exception)
        {
            throw new DominioException("El archivo no es una imagen válida. Use JPG o PNG.");
        }

        using (imagen)
        {
            var escala = Math.Min(1.0, (double)ladoMaximo / Math.Max(imagen.Width, imagen.Height));
            var ancho = Math.Max(1, (int)Math.Round(imagen.Width * escala));
            var alto = Math.Max(1, (int)Math.Round(imagen.Height * escala));

            using var destino = new Bitmap(ancho, alto);
            destino.SetResolution(96, 96);
            using (var lienzo = Graphics.FromImage(destino))
            {
                lienzo.CompositingQuality = CompositingQuality.HighQuality;
                lienzo.InterpolationMode = InterpolationMode.HighQualityBicubic;
                lienzo.SmoothingMode = SmoothingMode.HighQuality;
                lienzo.PixelOffsetMode = PixelOffsetMode.HighQuality;
                lienzo.Clear(Color.White);   // JPEG no tiene transparencia: fondo blanco
                lienzo.DrawImage(imagen, new Rectangle(0, 0, ancho, alto));
            }

            var codificador = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using var parametros = new EncoderParameters(1);
            parametros.Param[0] = new EncoderParameter(Encoder.Quality, 82L);
            using var salida = new MemoryStream();
            destino.Save(salida, codificador, parametros);
            return new ImagenProcesada(salida.ToArray(), "image/jpeg", ancho, alto);
        }
    }
}
