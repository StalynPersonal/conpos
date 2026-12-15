using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ConPOS.Comun.Reportes;

namespace ConPOS.Pruebas.Dominio;

/// <summary>Fase 12: exportación de reportes a Excel y PDF, y formatos 606/607 de la DGII.</summary>
public sealed class ReportesTests
{
    private static readonly DateTimeOffset Generado = new(2026, 11, 20, 19, 30, 0, TimeSpan.Zero); // 15:30 en RD

    private static DocumentoReporte Documento(int filas = 3) => new(
        "Ventas por producto", "Ferretería Ñandú SRL", "01/11/2026 al 20/11/2026", Generado, ["Faltan datos de Caja 2"],
        [
            new SeccionReporte("Por producto",
                [new("Producto"), new("Cantidad", TipoColumna.Cantidad), new("Venta", TipoColumna.Moneda), new("Margen", TipoColumna.Porcentaje), new("Fecha", TipoColumna.Fecha)],
                Enumerable.Range(1, filas).Select(i => (IReadOnlyList<object?>)[$"Tubería PVC ½\" ({i})", 2.5m * i, 1234.5m * i, 25m, new DateOnly(2026, 11, 1)]).ToList(),
                ["Total", 2.5m, 1234.5m, null, null]),
            new SeccionReporte("Por categoría: [plomería]", [new("Categoría"), new("Ventas", TipoColumna.Entero)], [["Plomería", 3]]),
        ]);

    [Fact]
    public void El_formato_de_pantalla_usa_las_convenciones_dominicanas()
    {
        Assert.Equal("1,234.50", FormatoReporte.Texto(1234.5m, TipoColumna.Moneda));
        Assert.Equal("2.5", FormatoReporte.Texto(2.5m, TipoColumna.Cantidad));
        Assert.Equal("25.00 %", FormatoReporte.Texto(25m, TipoColumna.Porcentaje));
        Assert.Equal("20/11/2026 15:30", FormatoReporte.Texto(Generado, TipoColumna.FechaHora));
        Assert.Equal(20m, FormatoReporte.Margen(100m, 80m));
        Assert.Equal(0m, FormatoReporte.Margen(0m, 10m));
        Assert.Equal("ventas-por-producto-20261120-1530.xlsx", Documento().NombreArchivo("xlsx"));
    }

    [Fact]
    public void El_excel_es_un_libro_valido_con_una_hoja_por_seccion_y_numeros_como_numeros()
    {
        var bytes = ExportadorExcel.Generar(Documento());

        using var zip = new ZipArchive(new MemoryStream(bytes));
        foreach (var entrada in zip.Entries)
        {
            using var lector = new StreamReader(entrada.Open());
            XDocument.Parse(lector.ReadToEnd()); // todas las partes son XML bien formado
        }

        var libro = Leer(zip, "xl/workbook.xml");
        Assert.Contains("name=\"Por producto\"", libro);
        Assert.Contains("name=\"Por categoría plomería\"", libro); // sin los caracteres que Excel no admite
        var hoja = Leer(zip, "xl/worksheets/sheet1.xml");
        Assert.Contains("Ferretería Ñandú SRL", hoja);
        Assert.Contains("Aviso: Faltan datos de Caja 2", hoja);
        Assert.Contains("Tubería PVC ½&quot; (1)", hoja);
        Assert.Contains("<v>1234.5</v>", hoja);
        Assert.Contains("s=\"8\"><v>1234.5</v>", hoja); // total en negrita con formato de moneda
        Assert.Contains("<v>46327</v>", hoja); // 01/11/2026 como fecha de Excel
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet2.xml"));
    }

    [Fact]
    public void El_pdf_tiene_una_tabla_de_referencias_correcta_y_pagina_las_tablas_largas()
    {
        var corto = ExportadorPdf.Generar(Documento());
        var largo = ExportadorPdf.Generar(Documento(filas: 200));

        foreach (var pdf in new[] { corto, largo })
        {
            var texto = Encoding.Latin1.GetString(pdf);
            Assert.StartsWith("%PDF-1.4", texto);
            Assert.EndsWith("%%EOF\n", texto);

            // Cada entrada de la tabla xref apunta exactamente al inicio de su objeto.
            var inicioXref = int.Parse(Regex.Match(texto, @"startxref\n(\d+)").Groups[1].Value);
            Assert.StartsWith("xref", texto[inicioXref..]);
            var entradas = Regex.Matches(texto[inicioXref..], @"(\d{10}) 00000 n ").Select(m => int.Parse(m.Groups[1].Value)).ToList();
            for (var i = 0; i < entradas.Count; i++)
            {
                Assert.StartsWith($"{i + 1} 0 obj", texto[entradas[i]..]);
            }

            // La longitud declarada de cada contenido coincide con el contenido.
            foreach (Match m in Regex.Matches(texto, @"<< /Length (\d+) >>\nstream\n"))
            {
                var inicio = m.Index + m.Length;
                Assert.Equal("endstream", texto.Substring(inicio + int.Parse(m.Groups[1].Value), 9));
            }
        }

        var paginasCorto = int.Parse(Regex.Match(Encoding.Latin1.GetString(corto), @"/Count (\d+)").Groups[1].Value);
        var textoLargo = Encoding.Latin1.GetString(largo);
        var paginasLargo = int.Parse(Regex.Match(textoLargo, @"/Count (\d+)").Groups[1].Value);
        Assert.Equal(1, paginasCorto);
        Assert.True(paginasLargo >= 3);
        Assert.Contains($"(P\\341gina 1 de {paginasLargo})", textoLargo); // á en WinAnsi
        Assert.Contains("(Tuber\\355a PVC \\275\" \\(200\\)) Tj", textoLargo); // í, ½ y paréntesis escapados
        Assert.Contains("(Aviso: Faltan datos de Caja 2) Tj", textoLargo);
        Assert.Contains("(25.00 %) Tj", textoLargo); // el valor más ancho de su columna no se recorta
        Assert.DoesNotContain("...) Tj", textoLargo);
    }

    [Fact]
    public void El_pdf_recorta_el_texto_que_no_cabe_y_va_apaisado_con_muchas_columnas()
    {
        var columnas = Enumerable.Range(1, 9).Select(i => new ColumnaReporte($"Columna {i}")).ToList();
        var fila = Enumerable.Range(1, 9).Select(_ => (object?)new string('X', 80)).ToList();
        var documento = new DocumentoReporte("Ancho", "Empresa", "Hoy", Generado, [], [new SeccionReporte("Ancho", columnas, [fila])]);

        var texto = Encoding.Latin1.GetString(ExportadorPdf.Generar(documento));

        Assert.Contains("/MediaBox [0 0 792 612]", texto);
        Assert.Contains("...) Tj", texto);
        Assert.DoesNotContain(new string('X', 80), texto);
    }

    [Fact]
    public void El_606_lleva_encabezado_y_23_campos_por_comprobante()
    {
        var txt = FormatosDgii.Generar606("101-00000-1", 2026, 11,
        [
            new Registro606("131-92205-8", 9, "B0100000123", null, new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 5), 0, 1000m, 180m, 0, 0, null, 0,
                FormaPago606.Efectivo),
            new Registro606("00112345678", 9, "E410000000001", null, new DateOnly(2026, 11, 6), null, 0, 2500m, 450m, 450m, 0, 3, 250m, FormaPago606.Credito),
        ]);

        var lineas = txt.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("606|101000001|202611|2", lineas[0]);
        var formal = lineas[1].Split('|');
        Assert.Equal(23, formal.Length);
        Assert.Equal(["131922058", "1", "09", "B0100000123", "", "20261105", "20261105", "0.00", "1000.00", "1000.00", "180.00"], formal[..11]);
        Assert.Equal("180.00", formal[14]); // ITBIS por adelantar
        Assert.Equal("01", formal[22]);
        var informal = lineas[2].Split('|');
        Assert.Equal(23, informal.Length);
        Assert.Equal("2", informal[1]); // cédula
        Assert.Equal("450.00", informal[11]); // ITBIS retenido
        Assert.Equal(["03", "250.00"], informal[16..18]); // retención de ISR
        Assert.Equal("04", informal[22]);
    }

    [Fact]
    public void El_607_reparte_el_cobro_por_forma_de_pago()
    {
        var txt = FormatosDgii.Generar607("101000001", 2026, 11,
        [
            new Registro607(null, "E320000000010", null, new DateOnly(2026, 11, 7), 100m, 18m, 118m, 0, 0, 0),
            new Registro607("131922058", "E340000000002", "E310000000005", new DateOnly(2026, 11, 8), 50m, 9m, 0, 0, 0, 59m),
            new Registro607(null, "E320000000011", null, new DateOnly(2026, 11, 9), 50m, 9m, 0, 0, 0, 0, OtrasFormas: 59m),
        ]);

        var lineas = txt.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("607|101000001|202611|3", lineas[0]);
        var consumo = lineas[1].Split('|');
        Assert.Equal(23, consumo.Length);
        Assert.Equal(["", "", "E320000000010", "", "01", "20261107", "", "100.00", "18.00"], consumo[..9]);
        Assert.Equal("118.00", consumo[16]);
        var nota = lineas[2].Split('|');
        Assert.Equal("E310000000005", nota[3]);
        Assert.Equal("59.00", nota[19]);
        // Pagada con nota de crédito: va en "otras formas de venta", el último campo.
        Assert.Equal("59.00", lineas[3].Split('|')[22]);
        Assert.Throws<ArgumentOutOfRangeException>(() => FormatosDgii.Generar607("1", 2026, 13, []));
    }

    private static string Leer(ZipArchive zip, string ruta)
    {
        using var lector = new StreamReader(zip.GetEntry(ruta)!.Open());
        return lector.ReadToEnd();
    }
}

/// <summary>Código de barras Code 128 (juego B) para el número interno de los documentos.</summary>
public sealed class Codigo128Tests
{
    [Theory]
    [InlineData("FAC-0101-000003")]
    [InlineData("CD-0101-000007")]
    [InlineData("A")]
    public void Empieza_y_termina_en_barra_con_el_largo_esperado(string texto)
    {
        var modulos = Codigo128.Modulos(texto);

        // start(11) + n*11 + control(11) + parada(13) = 11*(n+2) + 13 módulos.
        Assert.Equal(11 * (texto.Length + 2) + 13, modulos.Length);
        Assert.True(modulos[0]);               // arranca en barra
        Assert.True(modulos[^1]);              // termina en barra (barra de terminación)
    }

    [Fact]
    public void Arranca_con_el_patron_de_inicio_B_y_alinea_a_11_modulos()
    {
        var modulos = Codigo128.Modulos("CODE128");

        // El patrón del juego B de inicio (valor 104) es 211214 → barra(2) espacio(1) barra(1) espacio(2) barra(1) espacio(4).
        Assert.Equal([true, true, false, true, false], modulos[..5]);
        // Cada símbolo son 11 módulos y la parada añade 2 de terminación: (total − 2) es múltiplo de 11.
        Assert.Equal(0, (modulos.Length - 2) % 11);
    }
}

/// <summary>Comprobante de entrega en PDF (carta y térmico), con el código de barras del número de conduce.</summary>
public sealed class ComprobanteEntregaPdfTests
{
    private static DatosComprobanteEntrega Datos() => new(
        "Ferretería Ñandú SRL", "101000000", "Calle 1, Santiago", "809-555-0000",
        "CD-0101-000003", 1, new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero),
        "Constructora del Este", "Enviar a obra", "Residencial Las Palmas, lote 4",
        "Maestro Ramón", "001-1234567-8", "cajero1",
        [new LineaComprobanteEntrega("Varilla 1/2\"", 10, "und")],
        [new LineaComprobanteEntrega("Varilla 1/2\"", 5, "und")]);

    [Theory]
    [InlineData(FormatoComprobante.Carta)]
    [InlineData(FormatoComprobante.Termico)]
    public void El_pdf_es_estructuralmente_valido(FormatoComprobante formato)
    {
        var pdf = ComprobanteEntregaPdf.Generar(Datos(), formato);
        var texto = Encoding.Latin1.GetString(pdf);

        Assert.StartsWith("%PDF-1.4", texto);
        Assert.EndsWith("%%EOF\n", texto);

        var inicioXref = int.Parse(Regex.Match(texto, @"startxref\n(\d+)").Groups[1].Value);
        Assert.StartsWith("xref", texto[inicioXref..]);
        var entradas = Regex.Matches(texto[inicioXref..], @"(\d{10}) 00000 n ").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        for (var i = 0; i < entradas.Count; i++)
        {
            Assert.StartsWith($"{i + 1} 0 obj", texto[entradas[i]..]);
        }

        foreach (Match m in Regex.Matches(texto, @"<< /Length (\d+) >>\nstream\n"))
        {
            var inicio = m.Index + m.Length;
            Assert.Equal("endstream", texto.Substring(inicio + int.Parse(m.Groups[1].Value), 9));
        }

        // El bloque de firma y el número de conduce (con sus acentos en WinAnsi) están en el contenido.
        Assert.Contains("(Recib", texto);
        Assert.Contains("(CD-0101-000003)", texto);
    }
}

/// <summary>Cuadre de caja en PDF (carta): conteo por forma de pago, desglose de efectivo y firmas.</summary>
public sealed class CuadreCajaPdfTests
{
    private static DatosCuadreCaja Datos() => new(
        "Ferretería Ñandú SRL", "101000000", "Calle 1, Santiago", "809-555-0000",
        7, 1, "Sucursal Centro", "cajero1",
        new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2026, 12, 3, 20, 0, 0, TimeSpan.Zero),
        "supervisor1", new DateTimeOffset(2026, 12, 3, 20, 30, 0, TimeSpan.Zero),
        "Faltó RD$50 que el cajero repuso al día siguiente",
        [
            new LineaCuadreMetodo("Efectivo", 5000m, 5000m, 4950m, -50m),
            new LineaCuadreMetodo("Tarjeta", 3000m, 3000m, 3000m, 0m),
        ],
        [new LineaCuadreDenominacion(1000m, 4), new LineaCuadreDenominacion(500m, 1), new LineaCuadreDenominacion(100m, 4), new LineaCuadreDenominacion(50m, 1)]);

    [Fact]
    public void El_pdf_es_estructuralmente_valido_y_lleva_el_turno_las_formas_de_pago_y_las_firmas()
    {
        var pdf = CuadreCajaPdf.Generar(Datos());
        var texto = Encoding.Latin1.GetString(pdf);

        Assert.StartsWith("%PDF-1.4", texto);
        Assert.EndsWith("%%EOF\n", texto);

        var inicioXref = int.Parse(Regex.Match(texto, @"startxref\n(\d+)").Groups[1].Value);
        Assert.StartsWith("xref", texto[inicioXref..]);
        var entradas = Regex.Matches(texto[inicioXref..], @"(\d{10}) 00000 n ").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        for (var i = 0; i < entradas.Count; i++)
        {
            Assert.StartsWith($"{i + 1} 0 obj", texto[entradas[i]..]);
        }

        foreach (Match m in Regex.Matches(texto, @"<< /Length (\d+) >>\nstream\n"))
        {
            var inicio = m.Index + m.Length;
            Assert.Equal("endstream", texto.Substring(inicio + int.Parse(m.Groups[1].Value), 9));
        }

        Assert.Contains("(CUADRE DE CAJA)", texto);
        Assert.Contains("(Turno #7)", texto);
        Assert.Contains("(Efectivo)", texto);
        Assert.Contains("(Cuadrado por)", texto);
        Assert.Contains("(Revisado conforme)", texto);
    }
}
