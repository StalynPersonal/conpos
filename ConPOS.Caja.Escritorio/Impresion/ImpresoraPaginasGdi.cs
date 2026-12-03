using System.Drawing.Printing;
using System.Globalization;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Reportes;

namespace ConPOS.Caja.Escritorio.Impresion;

/// <summary>Dibuja un código de barras Code 128 con GDI+ (rectángulos), con el número legible centrado debajo.</summary>
internal static class BarrasGdi
{
    public static void Dibujar(Graphics g, string texto, float x, float y, float anchoModulo, float alto, Font fuente)
    {
        var modulos = Codigo128.Modulos(texto);
        var i = 0;
        while (i < modulos.Length)
        {
            if (!modulos[i])
            {
                i++;
                continue;
            }

            var inicio = i;
            while (i < modulos.Length && modulos[i])
            {
                i++;
            }

            g.FillRectangle(Brushes.Black, x + inicio * anchoModulo, y, (i - inicio) * anchoModulo, alto);
        }

        var ancho = modulos.Length * anchoModulo;
        var tamano = g.MeasureString(texto, fuente);
        g.DrawString(texto, fuente, Brushes.Black, x + (ancho - tamano.Width) / 2, y + alto + 1);
    }

    public static float Ancho(string texto, float anchoModulo) => Codigo128.Modulos(texto).Length * anchoModulo;
}

/// <summary>
/// Hoja carta (8½ × 11) con GDI+ de Windows, sin librerías externas. El PDF se genera con la misma
/// página enviada a "Microsoft Print to PDF" (incluida en Windows 10 y 11), así carta y PDF salen iguales.
/// </summary>
internal sealed class ImpresoraPaginasGdi : IImpresoraPaginas
{
    public const string ImpresoraPdf = "Microsoft Print to PDF";

    public IReadOnlyList<string> ImpresorasInstaladas() => PrinterSettings.InstalledPrinters.Cast<string>().Order().ToList();

    public Task ImprimirAsync(ContenidoPagina contenido, string? impresora, CancellationToken cancellationToken) =>
        Task.Run(() => Imprimir(contenido, impresora, null), cancellationToken);

    public Task GuardarPdfAsync(ContenidoPagina contenido, string ruta, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(ImpresoraPdf))
            {
                throw new InvalidOperationException($"Falta la impresora \"{ImpresoraPdf}\" de Windows para guardar el PDF.");
            }

            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }

            Imprimir(contenido, ImpresoraPdf, ruta);
        }, cancellationToken);

    private static void Imprimir(ContenidoPagina contenido, string? impresora, string? archivo)
    {
        using var documento = new PrintDocument
        {
            DocumentName = $"ConPOS · {contenido.Titulo}",
            // Sin la ventana "Imprimiendo página 1..." de Windows.
            PrintController = new StandardPrintController(),
        };

        if (impresora is not null)
        {
            documento.PrinterSettings.PrinterName = impresora;
        }

        if (!documento.PrinterSettings.IsValid)
        {
            throw new InvalidOperationException($"No se encontró la impresora \"{impresora ?? "predeterminada"}\".");
        }

        if (archivo is not null)
        {
            documento.PrinterSettings.PrintToFile = true;
            documento.PrinterSettings.PrintFileName = archivo;
        }

        var carta = documento.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.Letter);
        if (carta is not null)
        {
            documento.DefaultPageSettings.PaperSize = carta;
        }

        documento.DefaultPageSettings.Margins = new Margins(50, 50, 50, 50);

        using IDibujoPagina dibujo = contenido switch
        {
            PaginaVenta v => new DibujoVenta(v.Venta),
            PaginaTexto t => new DibujoTexto(t.Documento),
            _ => throw new NotSupportedException("Contenido de página no reconocido."),
        };

        documento.PrintPage += (_, e) => dibujo.Dibujar(e);
        documento.Print();
    }
}

internal interface IDibujoPagina : IDisposable
{
    void Dibujar(PrintPageEventArgs e);
}

/// <summary>Cuadre o comprobante de caja: el mismo texto del ticket, en letra de ancho fijo.</summary>
internal sealed class DibujoTexto(DocumentoTexto documento) : IDibujoPagina
{
    private readonly Font _normal = new("Consolas", 10);
    private readonly Font _negrita = new("Consolas", 10, FontStyle.Bold);
    private readonly Font _grande = new("Consolas", 14, FontStyle.Bold);
    private readonly Font _barras = new("Segoe UI", 8);
    private int _siguiente;

    public void Dibujar(PrintPageEventArgs e)
    {
        var g = e.Graphics!;
        var area = e.MarginBounds;
        float y = area.Top;

        while (_siguiente < documento.Lineas.Count)
        {
            var linea = documento.Lineas[_siguiente];
            var fuente = linea.Grande ? _grande : linea.Negrita ? _negrita : _normal;
            var alto = fuente.GetHeight(g);
            if (y + alto > area.Bottom)
            {
                e.HasMorePages = true;
                return;
            }

            // El formateador ya centró el texto con espacios: se dibuja tal cual.
            var texto = linea.Grande ? linea.Texto.Trim() : linea.Texto;
            var x = linea.Grande ? area.Left + (documento.Columnas * _normal.Size * 0.55f - g.MeasureString(texto, fuente).Width) / 2 : area.Left;
            g.DrawString(texto, fuente, Brushes.Black, Math.Max(area.Left, x), y);
            y += alto;
            _siguiente++;
        }

        // Código de barras del número del documento (ej. conduce), para buscarlo con el lector.
        if (documento.CodigoBarras is { Length: > 0 } barras)
        {
            var yBarras = y + 10;
            if (yBarras + 45 > area.Bottom)
            {
                e.HasMorePages = true;
                return;
            }

            var ancho = BarrasGdi.Ancho(barras, 1.2f);
            BarrasGdi.Dibujar(g, barras, area.Left + (area.Width - ancho) / 2, yBarras, 1.2f, 34f, _barras);
            y = yBarras + 50;
        }

        // Representación impresa del e-CF (ej. nota de crédito E34): el QR de consulta en la DGII, igual que
        // la factura. El código de seguridad y la fecha de firma ya salen en el texto del documento.
        if (documento.CodigoQr is { Length: > 0 } url)
        {
            var yQr = y + 8;
            if (yQr + 110 > area.Bottom)
            {
                e.HasMorePages = true;
                return;
            }

            DibujarQr(g, url, area.Left, yQr, 100f);
        }

        e.HasMorePages = false;
    }

    private static void DibujarQr(Graphics g, string texto, float x, float y, float lado)
    {
        using var generador = new QRCoder.QRCodeGenerator();
        using var datos = generador.CreateQrCode(texto, QRCoder.QRCodeGenerator.ECCLevel.M);
        var matriz = datos.ModuleMatrix;
        var modulo = lado / matriz.Count;
        for (var fila = 0; fila < matriz.Count; fila++)
        {
            for (var columna = 0; columna < matriz[fila].Count; columna++)
            {
                if (matriz[fila][columna])
                {
                    g.FillRectangle(Brushes.Black, x + columna * modulo, y + fila * modulo, modulo, modulo);
                }
            }
        }
    }

    public void Dispose()
    {
        _normal.Dispose();
        _negrita.Dispose();
        _grande.Dispose();
        _barras.Dispose();
    }
}

/// <summary>Factura en hoja carta: encabezado de la empresa, datos del comprobante, detalle, totales y pagos.</summary>
internal sealed class DibujoVenta(DocumentoVentaDto venta) : IDibujoPagina
{
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    private readonly Font _empresa = new("Segoe UI", 15, FontStyle.Bold);
    private readonly Font _titulo = new("Segoe UI", 11, FontStyle.Bold);
    private readonly Font _normal = new("Segoe UI", 9);
    private readonly Font _negrita = new("Segoe UI", 9, FontStyle.Bold);
    private readonly Font _total = new("Segoe UI", 12, FontStyle.Bold);
    private readonly Font _copia = new("Segoe UI", 48, FontStyle.Bold);
    private readonly Font _barras = new("Segoe UI", 8);
    private readonly Pen _linea = new(Color.FromArgb(160, 160, 160), 1);
    private readonly StringFormat _derecha = new() { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
    private readonly StringFormat _izquierda = new() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

    private int _siguiente;
    private int _pagina;

    public void Dibujar(PrintPageEventArgs e)
    {
        var g = e.Graphics!;
        var area = e.MarginBounds;
        _pagina++;

        if (venta.EsCopia)
        {
            using var marca = new SolidBrush(Color.FromArgb(40, 0, 0, 0));
            var tamano = g.MeasureString("COPIA", _copia);
            g.DrawString("COPIA", _copia, marca, area.Left + (area.Width - tamano.Width) / 2, area.Top + (area.Height - tamano.Height) / 2);
        }

        var y = Encabezado(g, area);
        if (_pagina == 1)
        {
            y = Cliente(g, area, y);
        }

        var columnas = Columnas(area, venta.PrecioIncluyeItbis);
        y = EncabezadoTabla(g, area, columnas, y);

        var altoFila = _normal.GetHeight(g) + 5;
        var limite = area.Bottom - 25;
        var dibujadas = 0;
        while (_siguiente < venta.Lineas.Count && y + altoFila <= limite)
        {
            Fila(g, columnas, venta.Lineas[_siguiente], y, altoFila, venta.PrecioIncluyeItbis);
            y += altoFila;
            _siguiente++;
            dibujadas++;
        }

        if (_siguiente < venta.Lineas.Count)
        {
            Pie(g, area);
            e.HasMorePages = true;
            return;
        }

        var filasTotales = 3 + venta.ItbisPorTasa.Count + venta.Pagos.Count + (venta.Cambio > 0 ? 1 : 0) + (venta.Ahorro > 0 ? 1 : 0)
            + (venta.DescuentoFactura > 0 ? 1 : 0);
        var altoTotales = filasTotales * altoFila + 40;
        if (y + altoTotales > limite && dibujadas > 0)
        {
            // Los totales pasan a la página siguiente.
            Pie(g, area);
            e.HasMorePages = true;
            return;
        }

        var yTotales = Totales(g, area, y + 10, altoFila);
        Observaciones(g, area, yTotales + 12);
        Pie(g, area);
        e.HasMorePages = false;
    }

    private float Encabezado(Graphics g, Rectangle area)
    {
        var e = venta.Encabezado;
        float y = area.Top;
        g.DrawString(e.Empresa, _empresa, Brushes.Black, area.Left, y);
        y += _empresa.GetHeight(g);
        foreach (var texto in new[] { $"RNC {e.Rnc}", e.Direccion, e.Telefono is { Length: > 0 } t ? $"Tel. {t}" : null, $"{e.Sucursal} · Caja {e.NumeroCaja}" })
        {
            if (!string.IsNullOrWhiteSpace(texto))
            {
                g.DrawString(texto, _normal, Brushes.Black, area.Left, y);
                y += _normal.GetHeight(g);
            }
        }

        // Recuadro del comprobante, a la derecha.
        var datos = new List<(string Etiqueta, string Valor)>
        {
            ("e-NCF:", venta.ENcf ?? "—"),
            ("Venta:", venta.Numero),
            ("Fecha:", venta.Fecha.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Cultura)),
        };

        var ancho = 270;
        var caja = new RectangleF(area.Right - ancho, area.Top, ancho, 35 + 19 * datos.Count);
        g.DrawRectangle(_linea, caja.X, caja.Y, caja.Width, caja.Height);
        var yc = caja.Top + 6;
        g.DrawString($"{TiposComprobante.Nombre(venta.TipoComprobante)} ({TiposComprobante.Codigo(venta.TipoComprobante)})", _titulo, Brushes.Black, new RectangleF(caja.X + 8, yc, ancho - 16, 22), _izquierda);
        yc += 24;
        foreach (var (etiqueta, valor) in datos)
        {
            g.DrawString(etiqueta, _normal, Brushes.Black, caja.X + 8, yc);
            g.DrawString(valor, _negrita, Brushes.Black, new RectangleF(caja.X + 92, yc, ancho - 100, 18), _izquierda);
            yc += 19;
        }

        // Código de barras del número de venta debajo del recuadro (para buscarla con el lector).
        const float anchoModulo = 1.1f;
        var anchoBarras = BarrasGdi.Ancho(venta.Numero, anchoModulo);
        BarrasGdi.Dibujar(g, venta.Numero, caja.Right - anchoBarras, caja.Bottom + 6, anchoModulo, 28f, _barras);

        return Math.Max(y, caja.Bottom + 6 + 28 + _barras.GetHeight(g) + 4) + 12;
    }

    private float Cliente(Graphics g, Rectangle area, float y)
    {
        g.DrawLine(_linea, area.Left, y, area.Right, y);
        y += 6;
        g.DrawString("Cliente:", _normal, Brushes.Black, area.Left, y);
        g.DrawString(venta.Cliente, _negrita, Brushes.Black, area.Left + 75, y);
        g.DrawString($"Cajero: {venta.Cajero}", _normal, Brushes.Black, new RectangleF(area.Left, y, area.Width, 18), _derecha);
        y += _normal.GetHeight(g) + 2;
        if (venta.ClienteDocumento is { } documento)
        {
            g.DrawString("RNC/Cédula:", _normal, Brushes.Black, area.Left, y);
            g.DrawString(documento, _negrita, Brushes.Black, area.Left + 75, y);
            y += _normal.GetHeight(g) + 2;
        }

        return y + 8;
    }

    private static (float X, float Ancho, bool Derecha, string Titulo)[] Columnas(Rectangle area, bool incluyeItbis)
    {
        // Modo "por fuera": una columna ITBIS a la derecha; Precio y Total se muestran sin ITBIS.
        float[] fijos = incluyeItbis
            ? new float[] { 90, 0, 60, 50, 80, 70, 90 }
            : new float[] { 85, 0, 50, 42, 72, 58, 78, 72 };
        var descripcion = area.Width - fijos.Sum();
        var anchos = fijos.Select((a, i) => i == 1 ? descripcion : a).ToArray();
        string[] titulos = incluyeItbis
            ? new[] { "Código", "Descripción", "Cant.", "Und", "Precio", "Desc.", "Total" }
            : new[] { "Código", "Descripción", "Cant.", "Und", "Precio", "Desc.", "Total", "ITBIS" };
        bool[] derecha = incluyeItbis
            ? new[] { false, false, true, false, true, true, true }
            : new[] { false, false, true, false, true, true, true, true };

        var resultado = new (float, float, bool, string)[anchos.Length];
        var x = (float)area.Left;
        for (var i = 0; i < anchos.Length; i++)
        {
            resultado[i] = (x, anchos[i], derecha[i], titulos[i]);
            x += anchos[i];
        }

        return resultado;
    }

    private float EncabezadoTabla(Graphics g, Rectangle area, (float X, float Ancho, bool Derecha, string Titulo)[] columnas, float y)
    {
        var alto = _negrita.GetHeight(g) + 6;
        g.FillRectangle(Brushes.Gainsboro, area.Left, y, area.Width, alto);
        foreach (var c in columnas)
        {
            g.DrawString(c.Titulo, _negrita, Brushes.Black, new RectangleF(c.X + 3, y + 3, c.Ancho - 6, alto), c.Derecha ? _derecha : _izquierda);
        }

        return y + alto + 2;
    }

    private void Fila(Graphics g, (float X, float Ancho, bool Derecha, string Titulo)[] columnas, LineaDocumentoDto linea, float y, float alto, bool incluyeItbis)
    {
        var descripcion = (linea.TasaItbis == TasaItbis.Exento ? $"{linea.Descripcion} (E)" : linea.Descripcion)
            + (linea.DescuentoPromocion > 0 ? $" · Oferta: {linea.Promocion} (−{linea.DescuentoPromocion.ToString("N2", Cultura)})" : "");
        var desc = linea.Manual > 0 ? $"{linea.DescuentoPorcentaje.ToString("0.##", Cultura)}%" : "";

        string[] valores;
        if (incluyeItbis)
        {
            valores =
            [
                linea.Codigo, descripcion, linea.Cantidad.ToString("0.####", Cultura), linea.Unidad,
                linea.Precio.ToString("N2", Cultura), desc, linea.Total.ToString("N2", Cultura),
            ];
        }
        else
        {
            // Precio y Total sin ITBIS; el ITBIS de la línea aparte, como en la factura DGII.
            var precioBase = Itbis.Desglosar(linea.Precio, linea.TasaItbis).BaseImponible;
            var totalBase = Itbis.Desglosar(linea.Total, linea.TasaItbis).BaseImponible;
            valores =
            [
                linea.Codigo, descripcion, linea.Cantidad.ToString("0.####", Cultura), linea.Unidad,
                precioBase.ToString("N2", Cultura), desc, totalBase.ToString("N2", Cultura),
                (linea.Total - totalBase).ToString("N2", Cultura),
            ];
        }

        for (var i = 0; i < columnas.Length; i++)
        {
            var c = columnas[i];
            g.DrawString(valores[i], _normal, Brushes.Black, new RectangleF(c.X + 3, y + 2, c.Ancho - 6, alto), c.Derecha ? _derecha : _izquierda);
        }

        g.DrawLine(Pens.Gainsboro, columnas[0].X, y + alto - 1, columnas[^1].X + columnas[^1].Ancho, y + alto - 1);
    }

    private float Totales(Graphics g, Rectangle area, float y, float alto)
    {
        var ancho = 300f;
        var x = area.Right - ancho;
        var inicio = y;
        void Renglon(string etiqueta, string valor, Font fuente)
        {
            g.DrawString(etiqueta, fuente, Brushes.Black, x, y);
            g.DrawString(valor, fuente, Brushes.Black, new RectangleF(x, y, ancho, alto + 4), _derecha);
            y += fuente.GetHeight(g) + 4;
        }

        Renglon("Subtotal (sin ITBIS)", venta.Subtotal.ToString("N2", Cultura), _normal);
        if (venta.Descuento > 0)
        {
            Renglon("Descuento aplicado", venta.Descuento.ToString("N2", Cultura), _normal);
        }

        if (venta.DescuentoFactura > 0)
        {
            Renglon($"  incluye oferta: {venta.PromocionFactura}", venta.DescuentoFactura.ToString("N2", Cultura), _normal);
        }

        foreach (var itbis in venta.ItbisPorTasa.Where(i => i.Tasa != TasaItbis.Exento))
        {
            Renglon($"ITBIS {(int)itbis.Tasa}%", itbis.Itbis.ToString("N2", Cultura), _normal);
        }

        g.DrawLine(_linea, x, y, area.Right, y);
        y += 4;
        Renglon("TOTAL RD$", venta.Total.ToString("N2", Cultura), _total);
        if (venta.Ahorro > 0)
        {
            Renglon("Usted ahorró RD$", venta.Ahorro.ToString("N2", Cultura), _normal);
        }

        // Pagos a la izquierda, a la altura de los totales.
        var yp = inicio;
        g.DrawString("Forma de pago", _negrita, Brushes.Black, area.Left, yp);
        yp += _negrita.GetHeight(g) + 2;
        foreach (var pago in venta.Pagos)
        {
            var texto = pago.Referencia is { } r ? $"{pago.Metodo} (ref. {r})" : pago.Metodo;
            g.DrawString($"{texto}: {pago.Monto.ToString("N2", Cultura)}", _normal, Brushes.Black, area.Left, yp);
            yp += _normal.GetHeight(g) + 2;
        }

        if (venta.Cambio > 0)
        {
            g.DrawString($"Cambio: {venta.Cambio.ToString("N2", Cultura)}", _negrita, Brushes.Black, area.Left, yp);
        }

        // Representación impresa del e-CF, en el centro: QR de consulta en la DGII, código de seguridad y fecha de firma.
        var xc = area.Left + 250f;
        float finCentro;
        if (venta.UrlQr is { } url && venta.CodigoSeguridad is { } codigo && venta.FechaFirma is { } firma)
        {
            DibujarQr(g, url, xc, inicio, 100f);
            g.DrawString($"Código de seguridad: {codigo}", _negrita, Brushes.Black, xc, inicio + 104);
            g.DrawString($"Fecha de firma: {firma.ToOffset(TimeSpan.FromHours(-4)).ToString("dd-MM-yyyy HH:mm:ss", Cultura)}", _normal, Brushes.Black, xc, inicio + 120);
            finCentro = inicio + 120 + _normal.GetHeight(g);
        }
        else
        {
            g.DrawString("Comprobante pendiente de firma digital", _negrita, Brushes.DimGray, xc, inicio);
            finCentro = inicio + _negrita.GetHeight(g);
        }

        return Math.Max(Math.Max(y, yp + _normal.GetHeight(g)), finCentro);
    }

    /// <summary>Observación/nota interna editada en el panel. Si está vacía no dibuja nada. Se recorta al área disponible.</summary>
    private float Observaciones(Graphics g, Rectangle area, float y)
    {
        if (string.IsNullOrWhiteSpace(venta.Observaciones))
        {
            return y;
        }

        g.DrawLine(_linea, area.Left, y, area.Right, y);
        y += 6;
        g.DrawString("Observaciones:", _negrita, Brushes.Black, area.Left, y);
        y += _negrita.GetHeight(g) + 2;
        var alto = Math.Max(_normal.GetHeight(g), area.Bottom - 22 - y);
        g.DrawString(venta.Observaciones.Trim(), _normal, Brushes.Black, new RectangleF(area.Left, y, area.Width, alto));
        return y;
    }

    private static void DibujarQr(Graphics g, string texto, float x, float y, float lado)
    {
        using var generador = new QRCoder.QRCodeGenerator();
        using var datos = generador.CreateQrCode(texto, QRCoder.QRCodeGenerator.ECCLevel.M);
        var matriz = datos.ModuleMatrix;
        var modulo = lado / matriz.Count;
        for (var fila = 0; fila < matriz.Count; fila++)
        {
            for (var columna = 0; columna < matriz[fila].Count; columna++)
            {
                if (matriz[fila][columna])
                {
                    g.FillRectangle(Brushes.Black, x + columna * modulo, y + fila * modulo, modulo, modulo);
                }
            }
        }
    }

    private void Pie(Graphics g, Rectangle area)
    {
        var baseTexto = venta.PrecioIncluyeItbis ? "Precios incluyen ITBIS" : "Precios sin ITBIS (ITBIS sumado aparte)";
        var texto = venta.Lineas.Any(l => l.TasaItbis == TasaItbis.Exento)
            ? $"{baseTexto} · (E) exento de ITBIS"
            : baseTexto;
        g.DrawLine(_linea, area.Left, area.Bottom - 18, area.Right, area.Bottom - 18);
        g.DrawString(texto, _normal, Brushes.DimGray, area.Left, area.Bottom - 15);
        g.DrawString($"Página {_pagina}", _normal, Brushes.DimGray, new RectangleF(area.Left, area.Bottom - 15, area.Width, 18), _derecha);
    }

    public void Dispose()
    {
        _empresa.Dispose();
        _titulo.Dispose();
        _normal.Dispose();
        _negrita.Dispose();
        _total.Dispose();
        _copia.Dispose();
        _barras.Dispose();
        _linea.Dispose();
        _derecha.Dispose();
        _izquierda.Dispose();
    }
}
