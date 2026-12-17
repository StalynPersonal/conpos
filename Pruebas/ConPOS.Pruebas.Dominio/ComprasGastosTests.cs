using System.Xml.Linq;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Fiscal.Comprobantes;
using ConPOS.Comun.Fiscal.Esquemas;
using ConPOS.Comun.Fiscal.Firma;

namespace ConPOS.Pruebas.Dominio;

public sealed class ComprasGastosTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 20, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoy = new(2026, 11, 20);
    private static readonly EmisorFiscal Emisor = new("101000001", "Ferretería El Constructor SRL", null, null, "Av. Duarte 123", null, null);

    private static Suplidor Formal() => new("Cementos del Caribe SA", "130000001", informal: false);

    private static Suplidor Informal()
    {
        var s = new Suplidor("Pedro Herrero", "00112345678", informal: true);
        s.Actualizar("Pedro Herrero", "00112345678", null, null, null, 15, true, true);
        return s;
    }

    private static DatosLineaRecepcion Linea(decimal cantidad, decimal costo, TasaItbis tasa = TasaItbis.General, string codigo = "CEM") =>
        new(Guid.CreateVersion7(), codigo, $"Artículo {codigo}", cantidad, costo, tasa);

    [Fact]
    public void La_orden_de_compra_se_recibe_por_partes()
    {
        var cemento = Guid.CreateVersion7();
        var varilla = Guid.CreateVersion7();
        var orden = new OrdenCompra(7, Guid.CreateVersion7(), Guid.CreateVersion7(), Ahora, null, CondicionPago.Contado, TiposBienServicio.CostoDeVenta,
            [new DatosLineaOrden(cemento, "CEM", "Cemento", 100, 350m), new DatosLineaOrden(varilla, "VAR", "Varilla", 50, 200m)]);
        Assert.Equal(("OC-000007", 45_000m), (orden.NumeroTexto, orden.TotalEsperado));
        Assert.Equal((CondicionPago.Contado, 9), (orden.Condicion, orden.TipoBienServicio));

        orden.RegistrarRecepcion(new Dictionary<Guid, decimal> { [cemento] = 100 });
        Assert.Equal(EstadoOrdenCompra.Parcial, orden.Estado);
        orden.RegistrarRecepcion(new Dictionary<Guid, decimal> { [varilla] = 50 });
        Assert.Equal(EstadoOrdenCompra.Recibida, orden.Estado);
        Assert.Throws<DominioException>(() => orden.RegistrarRecepcion(new Dictionary<Guid, decimal> { [cemento] = 1 }));
        Assert.Throws<DominioException>(orden.Cancelar);
    }

    [Fact]
    public void La_orden_pendiente_se_edita_pero_una_con_recepcion_no()
    {
        var cemento = Guid.CreateVersion7();
        var varilla = Guid.CreateVersion7();
        var otroSuplidor = Guid.CreateVersion7();
        var otroAlmacen = Guid.CreateVersion7();
        var orden = new OrdenCompra(8, Guid.CreateVersion7(), Guid.CreateVersion7(), Ahora, "primera", CondicionPago.Contado, TiposBienServicio.CostoDeVenta,
            [new DatosLineaOrden(cemento, "CEM", "Cemento", 100, 350m)]);

        // Pendiente: se reemplazan suplidor, almacén, notas, condición, tipo 606 y líneas.
        orden.Editar(otroSuplidor, otroAlmacen, "corregida", CondicionPago.Credito, 10, [new DatosLineaOrden(varilla, "VAR", "Varilla", 20, 200m)]);
        Assert.Equal((otroSuplidor, otroAlmacen, "corregida", 4_000m), (orden.SuplidorId, orden.AlmacenId, orden.Notas, orden.TotalEsperado));
        Assert.Equal((CondicionPago.Credito, 10), (orden.Condicion, orden.TipoBienServicio));
        Assert.Equal(varilla, Assert.Single(orden.Lineas).ProductoId);

        // Sin líneas no se permite.
        Assert.Throws<DominioException>(() => orden.Editar(otroSuplidor, otroAlmacen, null, CondicionPago.Contado, TiposBienServicio.CostoDeVenta, []));

        // Con una recepción (estado Parcial) ya no se edita.
        orden.RegistrarRecepcion(new Dictionary<Guid, decimal> { [varilla] = 5 });
        Assert.Equal(EstadoOrdenCompra.Parcial, orden.Estado);
        Assert.Throws<DominioException>(() => orden.Editar(otroSuplidor, otroAlmacen, "ya no", CondicionPago.Contado, TiposBienServicio.CostoDeVenta,
            [new DatosLineaOrden(cemento, "CEM", "Cemento", 1, 1m)]));
    }

    [Fact]
    public void La_recepcion_calcula_itbis_y_exige_el_ncf_del_suplidor()
    {
        Assert.Throws<DominioException>(() => RecepcionCompra.Registrar(1, Formal(), null, Guid.CreateVersion7(), Ahora, ComprobanteCompra.DelSuplidor, null,
            Hoy, CondicionPago.Contado, null, 9, 0, null, null, [Linea(10, 100m)]));
        Assert.Throws<DominioException>(() => RecepcionCompra.Registrar(1, Formal(), null, Guid.CreateVersion7(), Ahora, ComprobanteCompra.DelSuplidor, "B01-123",
            Hoy, CondicionPago.Contado, null, 9, 0, null, null, [Linea(10, 100m)]));
        Assert.Throws<DominioException>(() => RecepcionCompra.Registrar(1, Formal(), null, Guid.CreateVersion7(), Ahora, ComprobanteCompra.CompraE41, null,
            Hoy, CondicionPago.Contado, null, 9, 0, null, null, [Linea(10, 100m)]));   // E41 solo a informales

        var suplidor = Formal();
        suplidor.Actualizar(suplidor.Nombre, suplidor.Documento, null, null, null, 30, false, true);
        var recepcion = RecepcionCompra.Registrar(3, suplidor, null, Guid.CreateVersion7(), Ahora, ComprobanteCompra.DelSuplidor, "b0100000123",
            Hoy, CondicionPago.Credito, null, 9, 0, null, null, [Linea(10, 350m), Linea(2, 500m, TasaItbis.Exento, "LIB")]);

        Assert.Equal(("B0100000123", 4500m, 630m, 5130m), (recepcion.NcfSuplidor, recepcion.Subtotal, recepcion.Itbis, recepcion.Total));
        Assert.Equal(Hoy.AddDays(30), recepcion.Vencimiento);
        Assert.Equal(5130m, recepcion.APagar);
    }

    [Fact]
    public void La_retencion_de_isr_guarda_el_tipo_del_606_y_el_suplidor_su_valor_por_defecto()
    {
        var suplidor = Informal();
        var recepcion = RecepcionCompra.Registrar(5, suplidor, null, Guid.CreateVersion7(), Ahora, ComprobanteCompra.CompraE41, null,
            Hoy, CondicionPago.Contado, null, 9, 3m, null, null, [Linea(2, 1000m)], tipoRetencionIsr: 2);
        Assert.Equal((2, 3m, 60m), (recepcion.TipoRetencionIsr, recepcion.PorcentajeIsrRetenido, recepcion.IsrRetenido));

        // Sin porcentaje no hay tipo; sin tipo se usa 3 (otras rentas), como antes; un tipo inexistente se rechaza.
        Assert.Equal(((int?)null, 0m), TiposRetencionIsr.Validar(2, 0m));
        Assert.Equal(((int?)3, 10m), TiposRetencionIsr.Validar(null, 10m));
        Assert.Throws<DominioException>(() => TiposRetencionIsr.Validar(12, 10m));
        Assert.Throws<DominioException>(() => TiposRetencionIsr.Validar(1, 101m));
        Assert.Equal("2 · Servicios técnicos", TiposRetencionIsr.Opcion(2, 3m).Nombre);

        suplidor.DefinirRetencionIsr(1, 15m);
        Assert.Equal((1, 15m), (suplidor.TipoRetencionIsr, suplidor.PorcentajeIsr));
        suplidor.Actualizar("Pedro Herrero", "00112345678", null, null, null, 15, false, true); // pasa a formal: se borra
        Assert.Equal(((int?)null, 0m), (suplidor.TipoRetencionIsr, suplidor.PorcentajeIsr));
    }

    [Fact]
    public void El_E41_a_un_informal_retiene_itbis_e_isr_y_cumple_el_xsd()
    {
        using var certificado = ComprobantesFiscalesTests.CertificadoPrueba();
        var suplidor = Informal();
        var recepcion = RecepcionCompra.Registrar(4, suplidor, null, Guid.CreateVersion7(), Ahora, ComprobanteCompra.CompraE41, null,
            Hoy, CondicionPago.Contado, null, 9, 10, null, null, [Linea(3, 1000m), Linea(1, 250m, TasaItbis.Exento, "SRV")]);
        Assert.Equal((540m, 325m, 3790m, 2925m), (recepcion.ItbisRetenido, recepcion.IsrRetenido, recepcion.Total, recepcion.APagar));
        Assert.Throws<DominioException>(() => recepcion.AsignarENcf("E430000000001"));
        recepcion.AsignarENcf("E410000000001");

        var emitido = EmisionComprobante.EmitirCompra(recepcion, suplidor, Emisor, new DateOnly(2027, 12, 31), certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF41"));
        Assert.True(FirmadorXml.Verificar(emitido.Xml, out _));
        var raiz = XElement.Parse(emitido.Xml);
        Assert.Equal("00112345678", raiz.Element("Encabezado")!.Element("Comprador")!.Element("RNCComprador")!.Value);
        var totales = raiz.Element("Encabezado")!.Element("Totales")!;
        Assert.Equal(("3790.00", "540.00", "325.00"), (totales.Element("MontoTotal")!.Value, totales.Element("TotalITBISRetenido")!.Value, totales.Element("TotalISRRetencion")!.Value));
    }

    [Fact]
    public void El_gasto_menor_E43_cumple_el_xsd_y_no_lleva_itbis()
    {
        using var certificado = ComprobantesFiscalesTests.CertificadoPrueba();
        var categoria = new CategoriaGasto("Transporte", 2);
        Assert.Throws<DominioException>(() => Gasto.Registrar(1, Ahora, categoria, "Taxi", null, null, ComprobanteCompra.GastoMenorE43, null, 300m, 54m,
            MetodoPagoGasto.Efectivo, null, null, "admin"));

        var gasto = Gasto.Registrar(2, Ahora, categoria, "Motoconcho para entregar pedido", "Juan", null, ComprobanteCompra.GastoMenorE43, null, 250m, 0,
            MetodoPagoGasto.Efectivo, null, null, "admin");
        gasto.AsignarENcf("E430000000001");

        var emitido = EmisionComprobante.EmitirGastoMenor(gasto, Emisor, new DateOnly(2027, 12, 31), certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF43"));
        Assert.Contains("<MontoTotal>250.00</MontoTotal>", emitido.Xml);
        Assert.Throws<DominioException>(() => gasto.Clasificar(categoria, "Otro", null, null, ComprobanteCompra.Ninguno, null, 250m, 0));   // ya tiene E43
    }

    [Fact]
    public void El_gasto_de_caja_se_clasifica_sin_cambiar_el_efectivo_que_salio()
    {
        var gasto = Gasto.DeSalidaDeCaja(5, Guid.CreateVersion7(), Guid.CreateVersion7(), Ahora, "Pago de la luz", 1180m, "cajero");
        Assert.True(gasto.PorClasificar);
        var luz = new CategoriaGasto("Energía eléctrica", 2);

        Assert.Throws<DominioException>(() => gasto.Clasificar(luz, "Factura de luz", "Edesur", "101821256", ComprobanteCompra.DelSuplidor, "B0100004521", 1000m, 100m));
        gasto.Clasificar(luz, "Factura de luz noviembre", "Edesur", "101821256", ComprobanteCompra.DelSuplidor, "B0100004521", 1000m, 180m);

        Assert.False(gasto.PorClasificar);
        Assert.Equal((1180m, 2, MetodoPagoGasto.EfectivoCaja), (gasto.Total, gasto.TipoBienServicio, gasto.Metodo));
        Assert.Throws<DominioException>(() => Gasto.Registrar(6, Ahora, luz, "Luz", null, null, ComprobanteCompra.Ninguno, null, 100m, 0, MetodoPagoGasto.Credito, null, null, "admin"));
    }

    [Fact]
    public void El_gasto_a_credito_solo_se_le_debe_a_un_suplidor_de_gastos_o_ambos()
    {
        var luz = new CategoriaGasto("Energía eléctrica", 2);
        var suplidor = Formal();
        Assert.Equal(TipoSuplidor.Mercancia, suplidor.Tipo);
        Assert.Throws<DominioException>(() => Gasto.Registrar(7, Ahora, luz, "Luz", "Edenorte", null, ComprobanteCompra.DelSuplidor, "B1500000098", 100m, 0,
            MetodoPagoGasto.Credito, suplidor, null, "admin"));

        suplidor.DefinirTipo(TipoSuplidor.Ambos);
        var gasto = Gasto.Registrar(8, Ahora, luz, "Luz", "Edenorte", null, ComprobanteCompra.DelSuplidor, "B1500000098", 100m, 0,
            MetodoPagoGasto.Credito, suplidor, null, "admin");
        Assert.Equal(suplidor.Id, gasto.SuplidorId);
        Assert.True(suplidor.EsDeMercancia && suplidor.EsDeGastos);

        // El informal (E41) es de compras: no puede quedar solo de gastos.
        Assert.Throws<DominioException>(() => Informal().DefinirTipo(TipoSuplidor.Gastos));
    }

    [Fact]
    public void El_pago_a_suplidor_se_aplica_de_la_factura_mas_vieja_y_no_puede_sobrar()
    {
        var suplidor = Guid.CreateVersion7();
        var vieja = new CuentaPorPagar(suplidor, OrigenCuentaPorPagar.Compra, Guid.CreateVersion7(), "B0100000001", Ahora.AddDays(-40), Hoy.AddDays(-10), 1000m);
        var nueva = new CuentaPorPagar(suplidor, OrigenCuentaPorPagar.Compra, Guid.CreateVersion7(), "B0100000002", Ahora, Hoy.AddDays(30), 500m);
        Assert.Equal((-10, 30), (vieja.DiasParaVencer(Hoy), nueva.DiasParaVencer(Hoy)));

        Assert.Throws<DominioException>(() => new PagoSuplidor(1, suplidor, Ahora, 100m, MetodoPagoSuplidor.Transferencia, null, "admin"));
        var excesivo = new PagoSuplidor(1, suplidor, Ahora, 2000m, MetodoPagoSuplidor.Efectivo, null, "admin");
        Assert.Throws<DominioException>(() => excesivo.Aplicar([new CuentaPorPagar(suplidor, OrigenCuentaPorPagar.Compra, Guid.CreateVersion7(), "X", Ahora, Hoy, 10m)]));

        var pago = new PagoSuplidor(2, suplidor, Ahora, 1200m, MetodoPagoSuplidor.Cheque, "CHK-77", "admin");
        pago.Aplicar([vieja, nueva]);

        Assert.Equal((EstadoCuentaPorPagar.Pagada, 300m), (vieja.Estado, nueva.Saldo));
        Assert.Equal([1000m, 200m], pago.Aplicaciones.Select(a => a.Monto));
    }

    [Theory]
    [InlineData("B0100000001", "B0100000001")]
    [InlineData("e310000000123", "E310000000123")]
    [InlineData("B01-0000-0001", "B0100000001")]
    [InlineData("B01-0000001", null)]
    [InlineData("XYZ", null)]
    public void Valida_el_formato_del_ncf_del_suplidor(string ncf, string? esperado)
    {
        if (esperado is null)
        {
            Assert.Throws<DominioException>(() => FormatoNcf.Normalizar(ncf));
        }
        else
        {
            Assert.Equal(esperado, FormatoNcf.Normalizar(ncf));
        }
    }
}
