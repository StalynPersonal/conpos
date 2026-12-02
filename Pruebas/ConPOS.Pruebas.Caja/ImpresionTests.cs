using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Impresion;
using ConPOS.Caja.Infraestructura.Impresion;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Pruebas.Caja;

public sealed class ImpresionTests
{
    private static readonly EncabezadoDocumento Encabezado = new("Ferretería El Constructor", "101000001", "Av. Duarte 123, Santo Domingo", "809-555-0000", "Centro", 2);

    private static DocumentoVentaDto Documento(bool copia = false, DateOnly? vence = null) => new(
        Encabezado, "C2-000045", DateTimeOffset.UtcNow, "cajero", "Consumidor final", vence is null ? null : "101000002",
        vence is null ? TipoComprobanteFiscal.Consumo : TipoComprobanteFiscal.CreditoFiscal,
        vence is null ? "E320000000045" : "E310000000007", vence,
        [
            new LineaDocumentoDto("CEM-425", "Cemento gris Portland 42.5 kg tipo I para construcción general", 10, "FUNDA", 520m, 10, 520m, 4680m, TasaItbis.General),
            new LineaDocumentoDto("MAN-01", "Manual de plomería", 1, "UND", 250m, 0, 0, 250m, TasaItbis.Exento),
        ],
        4216.10m, 520m,
        [new ItbisPorTasaDto(TasaItbis.General, 3966.10m, 713.90m), new ItbisPorTasaDto(TasaItbis.Exento, 250m, 0)],
        713.90m, 4930m,
        [new PagoDocumentoDto("Efectivo", 5000m, null)],
        70m, copia);

    [Fact]
    public void El_ticket_lleva_el_e_ncf_pero_no_el_vencimiento_de_la_secuencia()
    {
        var consumo = FormateadorTicket.Venta(Documento(), 42).ComoTexto();
        Assert.Contains("E320000000045", consumo);
        Assert.DoesNotContain("Válido hasta", consumo);

        // El vencimiento de la secuencia va en el XML del e-CF, pero no se imprime en el ticket.
        var creditoFiscal = FormateadorTicket.Venta(Documento(vence: new DateOnly(2027, 12, 31)), 42).ComoTexto();
        Assert.Contains("E310000000007", creditoFiscal);
        Assert.DoesNotContain("Válido hasta", creditoFiscal);
        Assert.DoesNotContain("31/12/2027", creditoFiscal);
    }

    [Theory]
    [InlineData(32)]
    [InlineData(42)]
    [InlineData(48)]
    public void El_ticket_respeta_el_ancho_del_papel(int columnas)
    {
        var ticket = FormateadorTicket.Venta(Documento(), columnas);

        Assert.All(ticket.Lineas, l => Assert.True(
            (l.Grande ? l.Texto.Length * 2 : l.Texto.Length) <= columnas + (l.Grande ? 1 : 0), $"Línea demasiado larga ({columnas}): '{l.Texto}'"));
        var texto = ticket.ComoTexto();
        Assert.Contains("Cemento gris Portland", texto);
        Assert.Contains("-520.00", texto);
        Assert.Contains("ITBIS 18%", texto);
        Assert.DoesNotContain("ITBIS 0%", texto);
        Assert.Contains("4,930.00", texto);
        Assert.Contains("(E) = exento de ITBIS", texto);
    }

    [Fact]
    public void Los_valores_quedan_alineados_a_la_derecha()
    {
        var ticket = FormateadorTicket.Venta(Documento(), 42);

        var total = ticket.Lineas.Single(l => l.Texto.StartsWith("TOTAL"));
        Assert.Equal(42, total.Texto.Length);
        Assert.EndsWith("RD$ 4,930.00", total.Texto);
        Assert.True(total.Negrita);
    }

    [Fact]
    public void Codifica_esc_pos_con_tildes_gaveta_y_corte()
    {
        var ticket = FormateadorTicket.Venta(Documento(copia: true), 42);

        var bytes = CodificadorEscPos.Codificar(ticket, abrirGaveta: true);

        Assert.Equal(new byte[] { 0x1B, (byte)'@', 0x1B, (byte)'t', 2 }, bytes[..5]);
        Assert.Equal(CodificadorEscPos.PulsoGaveta, bytes[5..10]);
        Assert.Equal(new byte[] { 0x1D, (byte)'L' }, bytes[10..12]); // margen izquierdo (GS L) tras la gaveta
        Assert.True(bytes[12] > 0, "el margen izquierdo debe ser mayor que cero");
        Assert.Equal(new byte[] { 0x1D, (byte)'V', 66, 0 }, bytes[^4..]);
        Assert.Contains((byte)0xA1, bytes); // "í" de "Ferretería" en PC850 (en UTF-8 serían dos bytes)
        var texto = CodificadorEscPos.Codificacion.GetString(bytes);
        // En letra grande caben 21 caracteres: el nombre se parte en dos líneas.
        Assert.Contains("Ferretería El", texto);
        Assert.Contains("Constructor", texto);
        Assert.Contains("*** COPIA ***", texto);

        var sinGaveta = CodificadorEscPos.Codificar(ticket, abrirGaveta: false);
        Assert.NotEqual(CodificadorEscPos.PulsoGaveta, sinGaveta[5..10]);
    }

    [Fact]
    public void El_qr_del_ticket_usa_un_modulo_mas_pequeno_que_el_anterior()
    {
        using var ms = new System.IO.MemoryStream();
        CodificadorEscPos.EscribirQr(ms, "https://ecf.dgii.gov.do/certecf/ConsultaTimbre?RncEmisor=101000001&ENCF=E310000000007&MontoTotal=4930.00&CodigoSeguridad=AbCdEf");
        var bytes = ms.ToArray();

        // GS ( k 3 0 49 67 <modulo>: el byte siguiente es el tamaño del módulo del QR (antes 5, ahora más chico).
        var i = Indice(bytes, [0x1D, (byte)'(', (byte)'k', 3, 0, 49, 67]);
        Assert.True(i >= 0, "no se encontró el comando de tamaño de módulo del QR");
        Assert.InRange(bytes[i + 7], (byte)1, (byte)4);
    }

    private static int Indice(byte[] fuente, byte[] patron)
    {
        for (var i = 0; i + patron.Length <= fuente.Length; i++)
        {
            var coincide = true;
            for (var j = 0; j < patron.Length; j++)
            {
                if (fuente[i + j] != patron[j])
                {
                    coincide = false;
                    break;
                }
            }

            if (coincide)
            {
                return i;
            }
        }

        return -1;
    }

    [Fact]
    public void Las_firmas_del_cuadre_quedan_cada_una_bajo_su_linea()
    {
        var turno = new ConPOS.Comun.Dominio.Turnos.Turno(Guid.NewGuid(), Guid.NewGuid(), "cajero", "Juan Pérez", 1000m, DateTimeOffset.UtcNow);
        var cuadre = new ConPOS.Comun.Dominio.Turnos.CuadreTurno(1000m, 0, [], 0, 0, 0, 0, 0, 0);

        var lineas = FormateadorTicket.Cierre(Encabezado, turno, cuadre, [], 42).Lineas.Select(l => l.Texto).ToList();

        var rayas = lineas.Single(l => l.StartsWith('_'));
        var nombres = lineas[lineas.IndexOf(rayas) + 1];
        Assert.Equal(rayas.LastIndexOf(' ') + 1, nombres.IndexOf("Recibido por", StringComparison.Ordinal));
    }

    [Fact]
    public void La_prueba_de_impresion_muestra_el_ancho_y_las_tildes()
    {
        var prueba = FormateadorTicket.Prueba(Encabezado, 42, DateTimeOffset.UtcNow);

        Assert.Contains(prueba.Lineas, l => l.Texto == "123456789012345678901234567890123456789012");
        Assert.Contains("ñ Ñ", prueba.ComoTexto());
    }
}
