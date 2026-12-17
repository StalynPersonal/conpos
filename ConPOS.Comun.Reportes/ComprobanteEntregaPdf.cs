using System.Globalization;
using System.Text;
using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Reportes;

public enum FormatoComprobante
{
    /// <summary>Hoja carta 8½×11 para imprimir y archivar firmada.</summary>
    Carta = 1,

    /// <summary>Tira angosta de 80 mm (impresora térmica).</summary>
    Termico = 2,
}

/// <summary>Una línea del comprobante (lo que se entregó o lo que queda pendiente).</summary>
public sealed record LineaComprobanteEntrega(string Descripcion, decimal Cantidad, string Unidad);

/// <summary>Datos de un comprobante de entrega firmable (flujo 3.15: el cliente firma lo que recibió).</summary>
public sealed record DatosComprobanteEntrega(
    string EmpresaNombre,
    string? EmpresaRnc,
    string? EmpresaDireccion,
    string? EmpresaTelefono,
    string NumeroConduce,
    int SecuenciaEntrega,
    DateTimeOffset Fecha,
    string Cliente,
    string DestinoTexto,
    string? Direccion,
    string RecibidoPor,
    string? Cedula,
    string Entrego,
    IReadOnlyList<LineaComprobanteEntrega> Entregado,
    IReadOnlyList<LineaComprobanteEntrega> Pendiente,
    string? Observaciones = null,
    string? Politica = null)
{
    /// <summary>Secuencia 0: comprobante del despacho, aún sin entregar; quien recibe escribe a mano nombre y cédula.</summary>
    public bool ParaFirmar => SecuenciaEntrega <= 0;

    public string Etiqueta => ParaFirmar ? "Para firmar" : $"Entrega #{SecuenciaEntrega}";
}

/// <summary>
/// Comprobante de entrega en PDF (sin librerías de terceros), en dos formatos: carta para firmar y archivar, o
/// tira térmica de 80 mm. Lleva un bloque de firma "Recibí conforme" con nombre y cédula de quien recibe.
/// </summary>
public static class ComprobanteEntregaPdf
{
    public const string TipoContenido = "application/pdf";

    public static byte[] Generar(DatosComprobanteEntrega datos, FormatoComprobante formato) =>
        formato == FormatoComprobante.Termico ? Termico(datos) : Carta(datos);

    // ---------------------------------------------------------------- Carta 8½×11

    private static byte[] Carta(DatosComprobanteEntrega d)
    {
        const float ancho = 612f, alto = 792f, margen = 48f;
        var lienzo = new LienzoPdf(ancho, alto);
        lienzo.NuevaPagina();
        var util = ancho - 2 * margen;
        var y = margen;

        // Encabezado de la empresa.
        lienzo.Texto(margen, y, d.EmpresaNombre, true, 16);
        y += 20;
        if (!string.IsNullOrWhiteSpace(d.EmpresaRnc))
        {
            lienzo.Texto(margen, y, $"RNC {d.EmpresaRnc}", false, 9, 0.35f);
            y += 12;
        }

        foreach (var linea in new[] { d.EmpresaDireccion, d.EmpresaTelefono }.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            lienzo.Texto(margen, y, linea!, false, 9, 0.35f);
            y += 12;
        }

        // Título y número.
        y += 10;
        lienzo.Texto(margen, y, "COMPROBANTE DE ENTREGA", true, 14);
        lienzo.TextoDerecha(ancho - margen, y, d.Etiqueta, true, 12);
        y += 16;
        lienzo.Texto(margen, y, $"Conduce {d.NumeroConduce}", false, 10, 0.25f);
        lienzo.TextoDerecha(ancho - margen, y, d.Fecha.ToOffset(HoraDominicana.Desfase).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), false, 10, 0.25f);
        y += 18;

        // Código de barras del número de conduce (para buscarlo con el lector).
        var modulos = Codigo128.Modulos(d.NumeroConduce);
        var anchoModulo = Math.Min(1.1f, util / modulos.Length);
        lienzo.CodigoBarras(margen + (util - modulos.Length * anchoModulo) / 2, y, anchoModulo, 34, modulos);
        y += 40;
        lienzo.TextoCentrado(y, d.NumeroConduce, false, 8, 0.35f);
        y += 12;

        lienzo.Linea(margen, y, ancho - margen, y, 0.8f);
        y += 16;

        // Cliente y destino.
        lienzo.Texto(margen, y, $"Cliente: {d.Cliente}", false, 10);
        y += 13;
        lienzo.Texto(margen, y, $"Destino: {d.DestinoTexto}{(string.IsNullOrWhiteSpace(d.Direccion) ? "" : $" · {d.Direccion}")}", false, 10);
        y += 20;

        // Lo entregado en esta entrega.
        lienzo.Texto(margen, y, d.ParaFirmar ? "Mercancía a entregar" : "Mercancía entregada en esta entrega", true, 10);
        y += 15;
        y = TablaCarta(lienzo, margen, util, y, d.Entregado);

        // Lo que queda pendiente (si lo hay).
        if (d.ParaFirmar)
        {
            y += 12;
            lienzo.Texto(margen, y, "Si recibe solo una parte, anote al lado de cada artículo la cantidad recibida.", false, 9, 0.35f);
            y += 15;
        }

        if (d.Pendiente.Count > 0)
        {
            y += 12;
            lienzo.Texto(margen, y, "Queda pendiente de entregar", true, 10);
            y += 15;
            y = TablaCarta(lienzo, margen, util, y, d.Pendiente);
        }
        else if (!d.ParaFirmar)
        {
            y += 12;
            lienzo.Texto(margen, y, "Con esta entrega el conduce queda completo.", false, 9, 0.35f);
            y += 15;
        }

        // Observaciones del documento (si hay).
        if (!string.IsNullOrWhiteSpace(d.Observaciones))
        {
            y += 14;
            lienzo.Texto(margen, y, "Observaciones", true, 10);
            y += 14;
            foreach (var linea in Envolver(d.Observaciones!, util, 9))
            {
                lienzo.Texto(margen, y, linea, false, 9);
                y += 12;
            }
        }

        // Política fija de la empresa para el comprobante de entrega (si hay).
        if (!string.IsNullOrWhiteSpace(d.Politica))
        {
            y += 12;
            foreach (var linea in Envolver(d.Politica!, util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8, 0.4f);
                y += 11;
            }
        }

        // Bloque de firmas, anclado hacia el pie.
        var yFirmas = Math.Max(y + 40, alto - margen - 90);
        var mitad = (util - 30) / 2;
        FirmaCarta(lienzo, margen, yFirmas, mitad, "Entregó", d.Entrego, null);
        if (d.ParaFirmar)
        {
            FirmaCarta(lienzo, margen + mitad + 30, yFirmas, mitad, "Recibí conforme", "Nombre: ______________________________", "Cédula: ______________________________");
        }
        else
        {
            FirmaCarta(lienzo, margen + mitad + 30, yFirmas, mitad, "Recibí conforme", d.RecibidoPor, string.IsNullOrWhiteSpace(d.Cedula) ? null : $"Cédula: {d.Cedula}");
        }

        lienzo.Texto(margen, alto - margen + 14, $"ConPOS · {d.EmpresaNombre}", false, 8, 0.5f);
        return lienzo.Serializar($"Comprobante de entrega {d.NumeroConduce} · {d.Etiqueta}");
    }

    private static float TablaCarta(LienzoPdf lienzo, float margen, float util, float y, IReadOnlyList<LineaComprobanteEntrega> lineas)
    {
        var anchoCant = 90f;
        lienzo.Rectangulo(margen, y - 2, util, 15, 0.92f);
        lienzo.Texto(margen + 4, y + 9, "Artículo", true, 9);
        lienzo.TextoDerecha(margen + util - 4, y + 9, "Cantidad", true, 9);
        y += 16;
        foreach (var l in lineas)
        {
            lienzo.Texto(margen + 4, y + 9, Recortar(l.Descripcion, util - anchoCant - 10, false, 9), false, 9);
            lienzo.TextoDerecha(margen + util - 4, y + 9, $"{l.Cantidad.ToString("0.####", CultureInfo.InvariantCulture)} {l.Unidad}", false, 9);
            y += 14;
        }

        lienzo.Linea(margen, y, margen + util, y, 0.5f);
        return y;
    }

    private static void FirmaCarta(LienzoPdf lienzo, float x, float y, float ancho, string etiqueta, string nombre, string? extra)
    {
        lienzo.Linea(x, y, x + ancho, y, 0.8f);
        lienzo.Texto(x, y + 12, etiqueta, true, 9);
        lienzo.Texto(x, y + 24, nombre, false, 9);
        if (extra is not null)
        {
            lienzo.Texto(x, y + 36, extra, false, 9, 0.35f);
        }
    }

    // ---------------------------------------------------------------- Térmico 80 mm

    private static byte[] Termico(DatosComprobanteEntrega d)
    {
        const float ancho = 227f, margen = 10f; // 80 mm ≈ 227 pt
        var util = ancho - 2 * margen;

        // Primero medimos el alto necesario (una sola tira, sin paginar).
        var alto = AltoTermico(d, util);
        var lienzo = new LienzoPdf(ancho, alto);
        lienzo.NuevaPagina();
        var y = margen;

        lienzo.TextoCentrado(y, d.EmpresaNombre, true, 10);
        y += 13;
        if (!string.IsNullOrWhiteSpace(d.EmpresaRnc))
        {
            lienzo.TextoCentrado(y, $"RNC {d.EmpresaRnc}", false, 8);
            y += 10;
        }

        y += 4;
        lienzo.TextoCentrado(y, "COMPROBANTE DE ENTREGA", true, 9);
        y += 12;
        lienzo.TextoCentrado(y, $"Conduce {d.NumeroConduce} · {d.Etiqueta}", false, 8);
        y += 11;
        lienzo.TextoCentrado(y, d.Fecha.ToOffset(HoraDominicana.Desfase).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), false, 8);
        y += 12;

        // Código de barras del número de conduce.
        var modulos = Codigo128.Modulos(d.NumeroConduce);
        var anchoModulo = Math.Min(0.9f, util / modulos.Length);
        lienzo.CodigoBarras(margen + (util - modulos.Length * anchoModulo) / 2, y, anchoModulo, 26, modulos);
        y += 30;
        lienzo.TextoCentrado(y, d.NumeroConduce, false, 7, 0.35f);
        y += 11;

        y = LineaPunteada(lienzo, margen, util, y);

        foreach (var linea in EnvolverEtiqueta("Cliente: ", d.Cliente, util))
        {
            lienzo.Texto(margen, y, linea, false, 8);
            y += 10;
        }

        foreach (var linea in EnvolverEtiqueta("Destino: ", $"{d.DestinoTexto}{(string.IsNullOrWhiteSpace(d.Direccion) ? "" : $" · {d.Direccion}")}", util))
        {
            lienzo.Texto(margen, y, linea, false, 8);
            y += 10;
        }

        y += 4;
        lienzo.Texto(margen, y, d.ParaFirmar ? "A ENTREGAR" : "ENTREGADO", true, 8);
        y += 11;
        y = TablaTermico(lienzo, margen, util, y, d.Entregado);

        if (d.Pendiente.Count > 0)
        {
            y += 4;
            lienzo.Texto(margen, y, "PENDIENTE", true, 8);
            y += 11;
            y = TablaTermico(lienzo, margen, util, y, d.Pendiente);
        }

        if (!string.IsNullOrWhiteSpace(d.Observaciones))
        {
            y += 4;
            lienzo.Texto(margen, y, "OBSERVACIONES", true, 8);
            y += 10;
            foreach (var linea in Envolver(d.Observaciones!, util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8);
                y += 10;
            }
        }

        if (!string.IsNullOrWhiteSpace(d.Politica))
        {
            y += 4;
            foreach (var linea in Envolver(d.Politica!, util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8);
                y += 10;
            }
        }

        y += 6;
        y = LineaPunteada(lienzo, margen, util, y);
        y += 22;
        lienzo.Linea(margen, y, margen + util, y, 0.6f);
        y += 10;
        lienzo.Texto(margen, y, $"Entregó: {d.Entrego}", false, 8);
        y += 26;
        lienzo.Linea(margen, y, margen + util, y, 0.6f);
        y += 10;
        lienzo.Texto(margen, y, d.ParaFirmar ? "Recibí conforme" : $"Recibí conforme: {d.RecibidoPor}", false, 8);
        y += 10;
        if (d.ParaFirmar)
        {
            y += 8;
            lienzo.Texto(margen, y, "Nombre: ________________________", false, 8);
            y += 16;
            lienzo.Texto(margen, y, "Cédula: ________________________", false, 8);
        }
        else if (!string.IsNullOrWhiteSpace(d.Cedula))
        {
            lienzo.Texto(margen, y, $"Cédula: {d.Cedula}", false, 8);
        }

        return lienzo.Serializar($"Comprobante de entrega {d.NumeroConduce} · {d.Etiqueta}");
    }

    private static float TablaTermico(LienzoPdf lienzo, float margen, float util, float y, IReadOnlyList<LineaComprobanteEntrega> lineas)
    {
        foreach (var l in lineas)
        {
            var cant = $"{l.Cantidad.ToString("0.####", CultureInfo.InvariantCulture)} {l.Unidad}";
            foreach (var linea in Envolver(l.Descripcion, util, 8))
            {
                lienzo.Texto(margen, y, linea, false, 8);
                y += 10;
            }

            lienzo.TextoDerecha(margen + util, y - 10, cant, false, 8);
        }

        return y;
    }

    // ---------------------------------------------------------------- Alto de la tira térmica

    private static float AltoTermico(DatosComprobanteEntrega d, float util)
    {
        float alto = 10; // margen superior
        alto += 13; // nombre
        if (!string.IsNullOrWhiteSpace(d.EmpresaRnc)) alto += 10;
        alto += 4 + 12 + 11 + 12; // título, conduce/entrega, fecha
        alto += 30 + 11 + 6; // código de barras + número + punteada
        alto += EnvolverEtiqueta("Cliente: ", d.Cliente, util).Count * 10;
        alto += EnvolverEtiqueta("Destino: ", $"{d.DestinoTexto}{(string.IsNullOrWhiteSpace(d.Direccion) ? "" : $" · {d.Direccion}")}", util).Count * 10;
        alto += 4 + 11 + AltoTabla(d.Entregado, util);
        if (d.Pendiente.Count > 0)
        {
            alto += 4 + 11 + AltoTabla(d.Pendiente, util);
        }

        if (!string.IsNullOrWhiteSpace(d.Observaciones))
        {
            alto += 4 + 10 + Envolver(d.Observaciones!, util, 8).Count * 10;
        }

        if (!string.IsNullOrWhiteSpace(d.Politica))
        {
            alto += 4 + Envolver(d.Politica!, util, 8).Count * 10;
        }

        alto += 6 + 6 + 22 + 10 + 26 + 10 + 10; // punteada + bloque de firmas
        if (d.ParaFirmar) alto += 8 + 16 + 10;
        else if (!string.IsNullOrWhiteSpace(d.Cedula)) alto += 10;
        alto += 14; // margen inferior
        return alto;
    }

    private static float AltoTabla(IReadOnlyList<LineaComprobanteEntrega> lineas, float util) =>
        lineas.Sum(l => Envolver(l.Descripcion, util, 8).Count * 10f);

    // ---------------------------------------------------------------- Texto

    private static float LineaPunteada(LienzoPdf lienzo, float margen, float util, float y)
    {
        lienzo.Texto(margen, y, new string('-', Math.Max(1, (int)(util / 3.4f))), false, 8, 0.4f);
        return y + 8;
    }

    private static List<string> EnvolverEtiqueta(string etiqueta, string texto, float util)
    {
        var lineas = Envolver($"{etiqueta}{texto}", util, 8);
        return lineas.Count > 0 ? lineas : [etiqueta];
    }

    /// <summary>Parte el texto en líneas que caben en el ancho dado.</summary>
    private static List<string> Envolver(string texto, float ancho, float tamano)
    {
        var lineas = new List<string>();
        var palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var actual = new StringBuilder();
        foreach (var palabra in palabras)
        {
            var tentativa = actual.Length == 0 ? palabra : $"{actual} {palabra}";
            if (ExportadorPdf.Medir(tentativa, false, tamano) <= ancho || actual.Length == 0)
            {
                actual.Clear().Append(tentativa);
            }
            else
            {
                lineas.Add(actual.ToString());
                actual.Clear().Append(palabra);
            }
        }

        if (actual.Length > 0)
        {
            lineas.Add(actual.ToString());
        }

        return lineas.Count > 0 ? lineas : [texto];
    }

    private static string Recortar(string texto, float disponible, bool negrita, float tamano)
    {
        if (ExportadorPdf.Medir(texto, negrita, tamano) <= disponible)
        {
            return texto;
        }

        while (texto.Length > 0 && ExportadorPdf.Medir($"{texto}...", negrita, tamano) > disponible)
        {
            texto = texto[..^1];
        }

        return $"{texto}...";
    }
}
