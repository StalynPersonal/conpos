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

public sealed class CreditoDevolucionesTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 20, 15, 0, 0, TimeSpan.Zero);
    private static readonly EmisorFiscal Emisor = new("101000001", "Ferretería El Constructor SRL", null, "Centro", "Av. Duarte 123", null, null);
    private static readonly ClienteVenta Constructora = new("Constructora Díaz SRL", "131922058");

    private static DatosLineaVenta Linea(decimal cantidad, decimal precio, TasaItbis tasa = TasaItbis.General, decimal descuento = 0, string codigo = "A") =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), codigo, $"Artículo {codigo}", Guid.CreateVersion7(), "UND", cantidad, cantidad,
            precio, Montos.Redondear(precio * cantidad), descuento, tasa, null, null);

    private static Venta VentaCredito(Guid? clienteId, params DatosLineaVenta[] lineas)
    {
        var total = lineas.Sum(l => l.Importe - Montos.Redondear(l.Importe * l.DescuentoPorcentaje / 100m));
        return Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 10, Ahora, Guid.CreateVersion7(), "cajero",
            Constructora, TipoComprobanteFiscal.CreditoFiscal, lineas,
            [new DatosPago(MetodoPago.Efectivo, 100m, null), new DatosPago(MetodoPago.Credito, total - 100m, null)], clienteId, diasCredito: 30);
    }

    [Fact]
    public void La_venta_a_credito_exige_cliente_y_fija_la_fecha_limite()
    {
        Assert.Throws<DominioException>(() => VentaCredito(null, Linea(10, 118m)));

        var venta = VentaCredito(Guid.CreateVersion7(), Linea(10, 118m));

        Assert.Equal(1080m, venta.MontoCredito);
        Assert.True(venta.EsCredito);
        Assert.Equal(new DateOnly(2026, 12, 20), venta.FechaLimitePago);
        Assert.Equal(0m, venta.Cambio);
    }

    [Fact]
    public void El_e_cf_de_una_venta_a_credito_lleva_tipo_de_pago_credito_y_fecha_limite()
    {
        using var certificado = ComprobantesFiscalesTests.CertificadoPrueba();
        var venta = VentaCredito(Guid.CreateVersion7(), Linea(10, 118m));
        venta.AsignarENcf("E310000000005", new DateOnly(2027, 12, 31));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF31"));
        var idDoc = XElement.Parse(emitido.Xml).Element("Encabezado")!.Element("IdDoc")!;
        Assert.Equal("2", idDoc.Element("TipoPago")!.Value);
        Assert.Equal("20-12-2026", idDoc.Element("FechaLimitePago")!.Value);
        Assert.Contains(idDoc.Element("TablaFormasPago")!.Elements("FormaDePago"), f => f.Element("FormaPago")!.Value == "4" && f.Element("MontoPago")!.Value == "1080.00");
    }

    [Fact]
    public void El_e_cf_pagado_con_nota_de_credito_lleva_la_forma_de_pago_7()
    {
        using var certificado = ComprobantesFiscalesTests.CertificadoPrueba();
        var linea = Linea(10, 118m);
        var venta = Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 11, Ahora, Guid.CreateVersion7(), "cajero",
            Constructora, TipoComprobanteFiscal.CreditoFiscal, [linea],
            [new DatosPago(MetodoPago.NotaCredito, 180m, "E340000000003"), new DatosPago(MetodoPago.Efectivo, 1000m, null)]);
        venta.AsignarENcf("E310000000006", new DateOnly(2027, 12, 31));

        var emitido = EmisionComprobante.Emitir(venta, Emisor, certificado, Ahora);

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF31"));
        var formas = XElement.Parse(emitido.Xml).Element("Encabezado")!.Element("IdDoc")!.Element("TablaFormasPago")!.Elements("FormaDePago").ToList();
        Assert.Contains(formas, f => f.Element("FormaPago")!.Value == "7" && f.Element("MontoPago")!.Value == "180.00");
    }

    private static Devolucion Devolver(Venta venta, IReadOnlyDictionary<Guid, DevueltoLinea> previo, FormaReembolso forma, params (Guid Linea, decimal Cantidad)[] lineas) =>
        Devolucion.Registrar(Guid.CreateVersion7(), venta.TerminalId, 2, Guid.CreateVersion7(), 1, Ahora.AddDays(3), "cajero", "supervisor",
            "Producto defectuoso", venta, previo, lineas.Select(l => new DatosLineaDevolucion(l.Linea, l.Cantidad)).ToList(), forma);

    [Fact]
    public void Una_devolucion_parcial_y_luego_el_resto_suman_exactamente_lo_vendido()
    {
        var venta = VentaCredito(Guid.CreateVersion7(), Linea(3, 33.33m, descuento: 10), Linea(1, 250m, TasaItbis.Exento, codigo: "B"));
        venta.AsignarENcf("E310000000006", new DateOnly(2027, 12, 31));
        var tornillos = venta.Lineas.First();

        var primera = Devolver(venta, new Dictionary<Guid, DevueltoLinea>(), FormaReembolso.RebajaCredito, (tornillos.Id, 1));
        Assert.Equal(3, primera.CodigoModificacion);   // parcial: corrige montos
        Assert.Throws<DominioException>(() => Devolver(venta, new Dictionary<Guid, DevueltoLinea> { [tornillos.Id] = new(1, primera.Total) },
            FormaReembolso.Efectivo, (tornillos.Id, 2.5m)));

        var previo = new Dictionary<Guid, DevueltoLinea> { [tornillos.Id] = new(1, primera.Total) };
        var resto = Devolver(venta, previo, FormaReembolso.Efectivo, (tornillos.Id, 2), (venta.Lineas.Last().Id, 1));

        Assert.Equal(3, resto.CodigoModificacion);     // completa la venta, pero esta nota no vale la factura entera: corrige montos
        Assert.Equal(venta.Total, primera.Total + resto.Total);
        Assert.Equal(3m, primera.Lineas.Sum(l => l.CantidadBase) + resto.Lineas.Where(l => l.LineaVentaId == tornillos.Id).Sum(l => l.CantidadBase));

        // Devolver toda la venta de una sola vez sí la anula (código 1).
        var completa = Devolver(venta, new Dictionary<Guid, DevueltoLinea>(), FormaReembolso.Efectivo, (tornillos.Id, 3), (venta.Lineas.Last().Id, 1));
        Assert.Equal(1, completa.CodigoModificacion);
    }

    [Fact]
    public void Rebajar_del_credito_solo_aplica_a_ventas_a_credito()
    {
        var contado = Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 11, Ahora, Guid.CreateVersion7(), "cajero",
            ClienteVenta.Consumidor, TipoComprobanteFiscal.Consumo, [Linea(1, 100m)], [new DatosPago(MetodoPago.Efectivo, 100m, null)]);
        contado.AsignarENcf("E320000000009", new DateOnly(2027, 12, 31));

        Assert.Throws<DominioException>(() => Devolver(contado, new Dictionary<Guid, DevueltoLinea>(), FormaReembolso.RebajaCredito, (contado.Lineas.First().Id, 1)));
    }

    [Fact]
    public void La_nota_de_credito_firmada_cumple_el_xsd_y_referencia_la_venta()
    {
        using var certificado = ComprobantesFiscalesTests.CertificadoPrueba();
        var venta = VentaCredito(Guid.CreateVersion7(), Linea(4, 59m), Linea(2, 250m, TasaItbis.Exento, codigo: "B"));
        venta.AsignarENcf("E310000000007", new DateOnly(2027, 12, 31));
        var devolucion = Devolucion.Registrar(Guid.CreateVersion7(), venta.TerminalId, 2, Guid.CreateVersion7(), 1, Ahora.AddDays(45), "cajero", "supervisor",
            "Cliente devolvió mercancía en mal estado por transporte", venta, new Dictionary<Guid, DevueltoLinea>(),
            [new DatosLineaDevolucion(venta.Lineas.First().Id, 2)], FormaReembolso.Efectivo);
        Assert.Throws<DominioException>(() => devolucion.AsignarENcf("E320000000001"));
        devolucion.AsignarENcf("E340000000001");

        var emitido = EmisionComprobante.EmitirNotaCredito(devolucion, Emisor, certificado, Ahora.AddDays(45));

        Assert.Empty(ValidadorEsquemas.Validar(emitido.Xml, "ECF34"));
        var raiz = XElement.Parse(emitido.Xml);
        Assert.Equal("1", raiz.Element("Encabezado")!.Element("IdDoc")!.Element("IndicadorNotaCredito")!.Value);   // más de 30 días
        var referencia = raiz.Element("InformacionReferencia")!;
        Assert.Equal("E310000000007", referencia.Element("NCFModificado")!.Value);
        Assert.Equal("20-11-2026", referencia.Element("FechaNCFModificado")!.Value);
        Assert.Equal("3", referencia.Element("CodigoModificacion")!.Value);
        Assert.Equal("118.00", raiz.Element("Encabezado")!.Element("Totales")!.Element("MontoTotal")!.Value);
    }

    [Fact]
    public void La_cuenta_por_cobrar_se_salda_con_abonos_y_calcula_su_atraso()
    {
        var clienteId = Guid.CreateVersion7();
        var venta = VentaCredito(clienteId, Linea(10, 118m));
        var cuenta = CuentaPorCobrar.DeVenta(venta);

        Assert.Equal((venta.Id, clienteId, 1080m, new DateOnly(2026, 12, 20)), (cuenta.Id, cuenta.ClienteId, cuenta.Saldo, cuenta.Vencimiento));
        Assert.Equal(500m, cuenta.Aplicar(500m));
        Assert.Equal(580m, cuenta.Aplicar(1000m));   // solo lo que debía
        Assert.Equal(EstadoCuentaPorCobrar.Saldada, cuenta.Estado);
        Assert.Equal(0m, cuenta.Aplicar(10m));

        var otra = CuentaPorCobrar.DeVenta(VentaCredito(clienteId, Linea(10, 118m)));
        Assert.Equal(0, otra.DiasVencida(new DateOnly(2026, 12, 20)));
        Assert.Equal(45, otra.DiasVencida(new DateOnly(2027, 2, 3)));
        var antiguedad = AntiguedadSaldos.Calcular([otra], new DateOnly(2027, 2, 3));
        Assert.Equal((1080m, 1080m), (antiguedad.De31a60, antiguedad.Total));
    }

    [Fact]
    public void Un_abono_no_aplica_mas_de_lo_que_se_cobro()
    {
        Assert.Throws<DominioException>(() => Abono.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 1, Ahora,
            Guid.CreateVersion7(), "Constructora", 500m, MetodoPago.Efectivo, null, "cajero", [new DatosAplicacion(Guid.CreateVersion7(), 600m)]));
        Assert.Throws<DominioException>(() => Abono.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 1, Ahora,
            Guid.CreateVersion7(), "Constructora", 500m, MetodoPago.Credito, null, "cajero", []));

        var abono = Abono.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 7, Ahora,
            Guid.CreateVersion7(), "Constructora", 500m, MetodoPago.Transferencia, "TRF-9", "cajero", [new DatosAplicacion(Guid.CreateVersion7(), 300m)]);
        Assert.Equal(("RI-C2-000007", 200m), (abono.NumeroTexto, abono.SinAplicar));

        var conPrefijo = Abono.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, Guid.CreateVersion7(), 7, Ahora,
            Guid.CreateVersion7(), "Constructora", 500m, MetodoPago.Efectivo, null, "cajero", [], codigoCaja: "0203");
        Assert.Equal("RI-0203-000007", conPrefijo.NumeroTexto);
    }

    [Fact]
    public void El_conduce_se_entrega_por_partes_hasta_cerrarse()
    {
        var venta = VentaCredito(Guid.CreateVersion7(), Linea(20, 520m, codigo: "CEM"), Linea(5, 100m, codigo: "VAR"));
        var conduce = Conduce.Crear(Guid.CreateVersion7(), 3, venta, DestinoConduce.Obra, "Residencial Las Palmas, lote 4", "Ing. Pérez", "809-555-1111",
            [new DatosLineaConduce(venta.Lineas.First().Id, 20)]);
        var cemento = conduce.Lineas.Single();
        Assert.Equal(EstadoConduce.Pendiente, conduce.Estado);

        // Sin despachar no se cierra.
        Assert.Throws<DominioException>(() => conduce.RegistrarEntrega(Ahora, "Ing. Pérez", "001-1234567-8", "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 12 }));

        var todo = new Dictionary<Guid, decimal> { [cemento.Id] = 20 };
        Assert.Throws<DominioException>(() => conduce.Despachar(Ahora, "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 21 }));   // más de lo pendiente

        // Se despacha, no se entrega (cliente ausente) y vuelve a pendiente con el motivo.
        conduce.Despachar(Ahora, "almacen", todo);
        Assert.True(conduce.DespachoCompleto);
        Assert.Equal(EstadoConduce.Despachado, conduce.Estado);
        Assert.Throws<DominioException>(() => conduce.VolverAPendiente(Ahora, "supervisor", " "));   // el motivo es obligatorio
        conduce.VolverAPendiente(Ahora, "supervisor", "Cliente ausente");
        Assert.Equal((EstadoConduce.Pendiente, 1, 0m), (conduce.Estado, conduce.IntentosFallidos, cemento.EnCamino));

        // Segundo viaje: solo salen 12 (no es despacho completo); se entregan y vuelve a pendiente con el resto.
        conduce.Despachar(Ahora, "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 12 });
        Assert.False(conduce.DespachoCompleto);
        Assert.Throws<DominioException>(() => conduce.RegistrarEntrega(Ahora, "Ing. Pérez", "001-1234567-8", "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 13 }));   // más de lo despachado
        Assert.Throws<DominioException>(() => conduce.RegistrarEntrega(Ahora, "Ing. Pérez", null, "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 12 }));
        var primera = conduce.RegistrarEntrega(Ahora, "Ing. Pérez", "001-1234567-8", "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 12 });
        Assert.Equal((EstadoConduce.Pendiente, 8m), (conduce.Estado, cemento.Pendiente));
        Assert.Equal((1, "001-1234567-8"), (primera.Secuencia, primera.Cedula));

        conduce.Despachar(Ahora, "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 8 });
        Assert.True(conduce.DespachoCompleto);
        Assert.Throws<DominioException>(() => conduce.RegistrarEntrega(Ahora, "Ing. Pérez", "001", "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 9 }));
        var segunda = conduce.RegistrarEntrega(Ahora, "Maestro Juan", "002-7654321-0", "almacen", new Dictionary<Guid, decimal> { [cemento.Id] = 8 });
        Assert.Equal(EstadoConduce.Cerrado, conduce.Estado);
        Assert.Equal(2, conduce.Entregas.Count);
        Assert.Equal(2, segunda.Secuencia);   // la secuencia es correlativa dentro del conduce

        // Cerrado es definitivo.
        Assert.Throws<DominioException>(() => conduce.Despachar(Ahora, "almacen", todo));
        Assert.Throws<DominioException>(() => conduce.VolverAPendiente(Ahora, "almacen", "Otro"));

        // La línea de tiempo guarda cada paso con quién lo hizo.
        Assert.Equal(
            [TipoMovimientoConduce.Creado, TipoMovimientoConduce.Despachado, TipoMovimientoConduce.VueltaAPendiente, TipoMovimientoConduce.Despachado,
             TipoMovimientoConduce.Entrega, TipoMovimientoConduce.Despachado, TipoMovimientoConduce.Entrega],
            conduce.Movimientos.Select(m => m.Tipo));
        Assert.Equal(("supervisor", "Cliente ausente"), (conduce.Movimientos.ElementAt(2).Usuario, conduce.Movimientos.ElementAt(2).Detalle));
        Assert.Equal((EstadoConduce.Cerrado, 2), (conduce.Movimientos.Last().Estado, conduce.Movimientos.Last().SecuenciaEntrega));

        Assert.Throws<DominioException>(() => Conduce.Crear(Guid.CreateVersion7(), 4, venta, DestinoConduce.Domicilio, null, null, null,
            [new DatosLineaConduce(venta.Lineas.First().Id, 1)]));   // a domicilio sin dirección
        Assert.Throws<DominioException>(() => Conduce.Crear(Guid.CreateVersion7(), 0, venta, DestinoConduce.Obra, "Obra", null, null,
            [new DatosLineaConduce(venta.Lineas.First().Id, 1)]));   // sin número
    }

    [Fact]
    public void El_conduce_lleva_su_propio_consecutivo_de_la_caja()
    {
        var linea = Linea(20, 520m, codigo: "CEM");
        var venta = Venta.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, Guid.CreateVersion7(), 8, Ahora, Guid.CreateVersion7(), "cajero",
            Constructora, TipoComprobanteFiscal.CreditoFiscal, [linea], [new DatosPago(MetodoPago.Efectivo, linea.Importe, null)],
            Guid.CreateVersion7(), codigoCaja: "0101");
        var conduce = Conduce.Crear(Guid.CreateVersion7(), 1, venta, DestinoConduce.Almacen, null, null, null,
            [new DatosLineaConduce(venta.Lineas.First().Id, 20)]);

        Assert.Equal("CD-0101-000001", conduce.NumeroTexto);   // no repite el número de la venta
        Assert.Equal("FAC-0101-000008", conduce.NumeroVenta);
    }

    [Fact]
    public void La_cotizacion_vence_y_guarda_los_precios_cotizados()
    {
        var cotizacion = Cotizacion.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, 3, Ahora, 15, "cajero", Constructora,
            Guid.CreateVersion7(), TipoComprobanteFiscal.CreditoFiscal, [Linea(10, 520m, descuento: 5)]);

        Assert.Equal("COT-C2-000003", cotizacion.NumeroTexto);
        Assert.Equal(4940m, cotizacion.Total);
        Assert.Equal(new DateOnly(2026, 12, 5), cotizacion.VenceEn);
        Assert.False(cotizacion.EstaVencida(new DateOnly(2026, 12, 5)));
        Assert.True(cotizacion.EstaVencida(new DateOnly(2026, 12, 6)));

        cotizacion.MarcarFacturada(Guid.CreateVersion7());
        Assert.Equal(EstadoCotizacion.Facturada, cotizacion.Estado);
    }

    [Fact]
    public void La_cotizacion_y_la_devolucion_llevan_el_prefijo_de_sucursal_cuando_lo_tienen()
    {
        var cotizacion = Cotizacion.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, 3, Ahora, 15, "cajero", Constructora,
            Guid.CreateVersion7(), TipoComprobanteFiscal.CreditoFiscal, [Linea(10, 520m, descuento: 5)], codigoCaja: "0203");
        Assert.Equal("0203", cotizacion.CodigoCaja);
        Assert.Equal("COT-0203-000003", cotizacion.NumeroTexto);

        var venta = VentaCredito(Guid.CreateVersion7(), Linea(4, 59m));
        venta.AsignarENcf("E310000000008", new DateOnly(2027, 12, 31));
        var devolucion = Devolucion.Registrar(Guid.CreateVersion7(), venta.TerminalId, 2, Guid.CreateVersion7(), 7, Ahora.AddDays(1), "cajero", "supervisor",
            "Producto defectuoso", venta, new Dictionary<Guid, DevueltoLinea>(), [new DatosLineaDevolucion(venta.Lineas.First().Id, 1)],
            FormaReembolso.Efectivo, codigoCaja: "0203");
        Assert.Equal("0203", devolucion.CodigoCaja);
        Assert.Equal("DEV-0203-000007", devolucion.NumeroTexto);
    }

    [Fact]
    public void El_cliente_con_credito_necesita_limite_y_el_saldo_no_es_negativo()
    {
        var cliente = new Cliente("Constructora Díaz", "131-92205-8", TipoComprobanteFiscal.CreditoFiscal);
        Assert.Equal("131922058", cliente.Documento);
        Assert.Throws<DominioException>(() => cliente.ConfigurarCredito(true, 0, 30));
        Assert.Throws<DominioException>(() => new Cliente("Sin RNC", null, TipoComprobanteFiscal.CreditoFiscal));

        cliente.ConfigurarCredito(true, 50_000m, 30);
        cliente.ActualizarSaldo(12_000m, 0);
        Assert.Equal(38_000m, cliente.CreditoDisponible);
        cliente.ActualizarSaldo(-5m, -1m);
        Assert.Equal((0m, 0m), (cliente.Saldo, cliente.SaldoAFavor));
    }
}
