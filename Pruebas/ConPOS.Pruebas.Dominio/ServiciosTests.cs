using System.Xml.Linq;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Fiscal.Comprobantes;
using ConPOS.Comun.Fiscal.Esquemas;

namespace ConPOS.Pruebas.Dominio;

/// <summary>Productos tipo servicio: no son kits, van como servicio en el e-CF y en la NC, y no salen en el conduce.</summary>
public sealed class ServiciosTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 20, 15, 0, 0, TimeSpan.Zero);
    private static readonly EmisorFiscal Emisor = new("101000001", "Ferretería El Constructor SRL", null, "Centro", "Av. Duarte 123", null, null);
    private static readonly ClienteVenta Constructora = new("Constructora Díaz SRL", "131922058");

    private static Producto Producto(string codigo) =>
        new(codigo, null, $"Producto {codigo}", null, Guid.CreateVersion7(), null, Guid.CreateVersion7(), TasaItbis.General, 0);

    private static DatosLineaVenta Linea(string codigo, decimal cantidad, decimal precio, bool esServicio = false) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), codigo, $"Artículo {codigo}", Guid.CreateVersion7(), "UND", cantidad, cantidad,
            precio, Montos.Redondear(precio * cantidad), 0, TasaItbis.General, null, null, EsServicio: esServicio);

    /// <summary>Venta E31: 10 tubos (bien) + 1 instalación (servicio).</summary>
    private static Venta VentaConServicio()
    {
        var lineas = new[] { Linea("TUB", 10, 118m), Linea("INS", 1, 1180m, esServicio: true) };
        var venta = Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 10, Ahora, Guid.CreateVersion7(), "cajero",
            Constructora, TipoComprobanteFiscal.CreditoFiscal, lineas, [new DatosPago(MetodoPago.Efectivo, lineas.Sum(l => l.Importe), null)]);
        venta.AsignarENcf("E310000000007", new DateOnly(2027, 12, 31));
        return venta;
    }

    private static IEnumerable<(string Codigo, string Indicador)> Indicadores(string xml) =>
        XElement.Parse(xml).Element("DetallesItems")!.Elements("Item").Select(i =>
            (i.Element("TablaCodigosItem")!.Element("CodigosItem")!.Element("CodigoItem")!.Value, i.Element("IndicadorBienoServicio")!.Value));

    [Fact]
    public void Un_servicio_no_puede_ser_kit_ni_un_kit_servicio()
    {
        var instalacion = Producto("INS");
        instalacion.CambiarEsServicio(true);
        Assert.True(instalacion.EsServicio);
        Assert.Throws<DominioException>(() => instalacion.DefinirComponentes([new DatosComponente(Guid.CreateVersion7(), 1)]));

        var kit = Producto("KIT");
        kit.DefinirComponentes([new DatosComponente(Guid.CreateVersion7(), 2)]);
        Assert.Throws<DominioException>(() => kit.CambiarEsServicio(true));

        instalacion.CambiarEsServicio(false);
        instalacion.DefinirComponentes([new DatosComponente(Guid.CreateVersion7(), 1)]);
        Assert.True(instalacion.EsKit);
    }

    [Fact]
    public void El_e_cf_y_la_nota_de_credito_marcan_el_servicio_con_indicador_2()
    {
        using var certificado = ComprobantesFiscalesTests.CertificadoPrueba();
        var venta = VentaConServicio();
        Assert.True(venta.Lineas.Single(l => l.Codigo == "INS").EsServicio);

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);
        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF31"));
        Assert.Equal([("TUB", "1"), ("INS", "2")], Indicadores(emitido.Xml));

        var instalacion = venta.Lineas.Single(l => l.Codigo == "INS");
        var devolucion = Devolucion.Registrar(Guid.CreateVersion7(), venta.TerminalId, 2, Guid.CreateVersion7(), 1, Ahora.AddDays(1), "cajero", "supervisor",
            "No se instaló", venta, new Dictionary<Guid, DevueltoLinea>(), [new DatosLineaDevolucion(instalacion.Id, 1)], FormaReembolso.Efectivo);
        Assert.True(devolucion.Lineas.Single().EsServicio);
        devolucion.AsignarENcf("E340000000004");
        var nota = GeneradorEcf.CrearNotaCredito(devolucion, Emisor, Ahora);
        Assert.Equal([("INS", "2")], Indicadores(nota));
    }

    [Fact]
    public void El_conduce_deja_fuera_los_servicios()
    {
        var venta = VentaConServicio();
        var conduce = Conduce.Crear(Guid.CreateVersion7(), 1, venta, DestinoConduce.Almacen, null, null, null,
            venta.Lineas.Select(l => new DatosLineaConduce(l.Id, l.Cantidad)).ToList());
        Assert.Equal("TUB", conduce.Lineas.Single().Codigo);

        // Si solo se pidió el servicio, no hay nada que despachar.
        Assert.Throws<DominioException>(() => Conduce.Crear(Guid.CreateVersion7(), 2, venta, DestinoConduce.Almacen, null, null, null,
            [new DatosLineaConduce(venta.Lineas.Single(l => l.EsServicio).Id, 1)]));
    }
}
