using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Pruebas.Dominio;

public sealed class VentasYTurnosTests
{
    private static readonly Guid Terminal = Guid.CreateVersion7();
    private static readonly Guid TurnoId = Guid.CreateVersion7();
    private static readonly Guid Usuario = Guid.CreateVersion7();

    private static DatosLineaVenta Linea(decimal importe, decimal descuento = 0, TasaItbis tasa = TasaItbis.General, decimal cantidad = 1) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "COD", "Artículo", Guid.CreateVersion7(), "UND",
            cantidad, cantidad, importe / cantidad, importe, descuento, tasa, null, null);

    private static Venta Registrar(IReadOnlyCollection<DatosLineaVenta> lineas, IReadOnlyCollection<DatosPago> pagos,
        ClienteVenta? cliente = null, TipoComprobanteFiscal tipo = TipoComprobanteFiscal.Consumo) =>
        Venta.Registrar(Guid.CreateVersion7(), Terminal, 2, TurnoId, 45, DateTimeOffset.UtcNow, Usuario, "cajero",
            cliente ?? ClienteVenta.Consumidor, tipo, lineas, pagos);

    [Fact]
    public void Calcula_totales_con_descuento_e_itbis_por_linea()
    {
        // 5,200.00 (18%) con 10% de descuento + 190.00 exento.
        var venta = Registrar(
            [Linea(5200m, 10), Linea(190m, tasa: TasaItbis.Exento)],
            [new DatosPago(MetodoPago.Efectivo, 5000m, null)]);

        var cemento = venta.Lineas.First();
        Assert.Equal(520m, cemento.Descuento);
        Assert.Equal(4680m, cemento.Total);
        Assert.Equal(3966.10m, cemento.BaseImponible);
        Assert.Equal(713.90m, cemento.Itbis);

        Assert.Equal(4870m, venta.Total);
        Assert.Equal(520m, venta.Descuento);
        Assert.Equal(713.90m, venta.Itbis);
        Assert.Equal(venta.Total, venta.Subtotal + venta.Itbis);
        Assert.Equal(130m, venta.Cambio);
        Assert.Equal("FAC-C2-000045", venta.NumeroTexto);   // sin prefijo de sucursal: formato anterior
        Assert.Equal([1, 2], venta.Lineas.Select(l => l.Orden));
    }

    [Fact]
    public void El_numero_lleva_el_prefijo_de_sucursal_y_caja_cuando_lo_tiene()
    {
        var venta = Venta.Registrar(Guid.CreateVersion7(), Terminal, 2, TurnoId, 45, DateTimeOffset.UtcNow, Usuario, "cajero",
            ClienteVenta.Consumidor, TipoComprobanteFiscal.Consumo, [Linea(100m)], [new DatosPago(MetodoPago.Efectivo, 100m, null)],
            codigoCaja: "0203");

        Assert.Equal("0203", venta.CodigoCaja);
        Assert.Equal("FAC-0203-000045", venta.NumeroTexto);
    }

    [Fact]
    public void Acepta_pagos_mixtos_con_dos_tarjetas_y_efectivo()
    {
        var venta = Registrar(
            [Linea(7489m)],
            [
                new DatosPago(MetodoPago.Tarjeta, 3000m, "APR-1"),
                new DatosPago(MetodoPago.Tarjeta, 2489m, "APR-2"),
                new DatosPago(MetodoPago.Efectivo, 2500m, null),
            ]);

        Assert.Equal(3, venta.Pagos.Count);
        Assert.Equal(500m, venta.Cambio);
    }

    [Fact]
    public void Rechaza_pago_insuficiente_y_tarjeta_que_supera_el_total()
    {
        var falta = Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.Efectivo, 60m, null)]));
        Assert.Contains("Falta cobrar RD$ 40.00", falta.Message);

        var tarjeta = Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.Tarjeta, 120m, null)]));
        Assert.Contains("solo el efectivo da cambio", tarjeta.Message);

        Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.Credito, 100m, null)]));
        Assert.Throws<DominioException>(() => Registrar([], [new DatosPago(MetodoPago.Efectivo, 1m, null)]));
        Assert.Throws<DominioException>(() => Registrar([Linea(100m, descuento: 120)], [new DatosPago(MetodoPago.Efectivo, 100m, null)]));
    }

    [Fact]
    public void La_nota_de_credito_como_pago_exige_su_e_ncf_E34_y_no_da_cambio()
    {
        var venta = Registrar([Linea(100m)], [new DatosPago(MetodoPago.NotaCredito, 60m, "E340000000007"), new DatosPago(MetodoPago.Efectivo, 50m, null)]);
        Assert.Equal((10m, 0m), (venta.Cambio, venta.MontoCredito));

        var sinNota = Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.NotaCredito, 100m, null)]));
        Assert.Contains("e-NCF de la nota de crédito", sinNota.Message);
        Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.NotaCredito, 100m, "E320000000001")]));
        Assert.Contains("solo el efectivo da cambio",
            Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.NotaCredito, 120m, "E340000000007")])).Message);
    }

    [Fact]
    public void El_credito_fiscal_exige_rnc_o_cedula_valido()
    {
        Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.Efectivo, 100m, null)],
            new ClienteVenta("Constructora", null), TipoComprobanteFiscal.CreditoFiscal));

        var invalido = Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.Efectivo, 100m, null)],
            new ClienteVenta("Constructora", "1234"), TipoComprobanteFiscal.CreditoFiscal));
        Assert.Equal(Venta.DocumentoInvalido, invalido.Message);

        var venta = Registrar([Linea(100m)], [new DatosPago(MetodoPago.Efectivo, 100m, null)],
            new ClienteVenta("Constructora", "1-01-00000-1"), TipoComprobanteFiscal.CreditoFiscal);
        Assert.Equal("101000001", venta.ClienteDocumento);

        Assert.Throws<DominioException>(() => Registrar([Linea(100m)], [new DatosPago(MetodoPago.Efectivo, 100m, null)],
            tipo: TipoComprobanteFiscal.NotaCredito));
    }

    [Fact]
    public void El_cuadre_resta_el_cambio_y_los_retiros()
    {
        var cuadre = CuadreTurno.Calcular(
            fondoInicial: 5000m,
            cantidadVentas: 3,
            totalVendido: 9000m,
            pagosBrutos:
            [
                new CobroPorMetodo(MetodoPago.Efectivo, 2, 6500m),
                new CobroPorMetodo(MetodoPago.Tarjeta, 1, 3000m),
            ],
            cambioEntregado: 500m,
            movimientos:
            [
                (TipoMovimientoCaja.Entrada, 1000m),
                (TipoMovimientoCaja.Salida, 200m),
                (TipoMovimientoCaja.Retiro, 4000m),
            ]);

        Assert.Equal(6000m, cuadre.VentasEfectivo);
        Assert.Equal(3000m, cuadre.Cobros.Single(c => c.Metodo == MetodoPago.Tarjeta).Monto);
        Assert.Equal(5000m + 6000m + 1000m - 200m - 4000m, cuadre.EfectivoEsperado);
        Assert.Equal(1, cuadre.CantidadRetiros);
    }

    private static readonly Dictionary<MetodoPago, decimal> Tolerancias = new() { [MetodoPago.Efectivo] = 50m };

    [Fact]
    public void El_cierre_es_ciego_y_el_cuadre_con_diferencia_mayor_a_la_tolerancia_exige_motivo()
    {
        var turno = new Turno(Terminal, Usuario, "cajero", "Juan Pérez", 5000m, DateTimeOffset.UtcNow);
        ConteoDenominacion[] conteo = [new(2000m, 12), new(500m, 2)]; // 25,000 declarado

        // Cierre ciego: no valida tolerancia ni pide autorización; queda pendiente de cuadre.
        DeclaracionCuadre[] metodos = [new(MetodoPago.Efectivo, 25100m, 25000m), new(MetodoPago.Tarjeta, 5000m, 5000m)];
        turno.Cerrar(25100m, 30000m, conteo, metodos, "cajero", DateTimeOffset.UtcNow);
        Assert.True(turno.PendienteDeCuadre);
        Assert.False(turno.EstaAbierto);
        Assert.Null(turno.EfectivoContado);          // todavía sin cuadrar
        Assert.Equal(2, turno.Denominaciones.Count);
        Assert.Throws<DominioException>(() => turno.Cerrar(0, 0, [], metodos, "cajero", DateTimeOffset.UtcNow));

        // Cuadre: el autorizado cuenta 25,000 (faltan 100 vs 25,100) → supera la tolerancia → exige motivo.
        var sinMotivo = Assert.Throws<DominioException>(() =>
            turno.Cuadrar([(MetodoPago.Efectivo, 25000m), (MetodoPago.Tarjeta, 5000m)], Tolerancias, null, "encargado", DateTimeOffset.UtcNow));
        Assert.Contains("motivo", sinMotivo.Message);
        Assert.True(turno.PendienteDeCuadre);

        turno.Cuadrar([(MetodoPago.Efectivo, 25000m), (MetodoPago.Tarjeta, 5000m)], Tolerancias, "Faltante en cambio", "encargado", DateTimeOffset.UtcNow);

        Assert.Equal(EstadoTurno.Cuadrado, turno.Estado);
        Assert.Equal(25000m, turno.EfectivoContado);
        Assert.Equal(-100m, turno.Diferencia);
        Assert.Equal("encargado", turno.CuadradoPor);
        Assert.Equal(0m, turno.CuadreMetodos.Single(m => m.Metodo == MetodoPago.Tarjeta).Diferencia);  // la tarjeta cuadra exacta
        // No se cuadra dos veces.
        Assert.Throws<DominioException>(() => turno.Cuadrar([(MetodoPago.Efectivo, 25000m)], Tolerancias, null, "encargado", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Las_formas_de_pago_normalizan_el_nombre_y_el_efectivo_no_se_desactiva()
    {
        var visa = new FormaPago("  Tarjeta   Visa/MC ", MetodoPago.Tarjeta);
        Assert.Equal("Tarjeta Visa/MC", visa.Nombre);
        Assert.False(visa.EsBase);
        visa.CambiarEstado(false);
        Assert.False(visa.Activa);

        var iniciales = FormaPago.CrearIniciales();
        Assert.Equal(Enum.GetValues<MetodoPago>().Length, iniciales.Count);
        Assert.All(iniciales, f => Assert.True(f.EsBase));

        var efectivo = iniciales.Single(f => f.Tipo == MetodoPago.Efectivo);
        Assert.Throws<DominioException>(() => efectivo.CambiarEstado(false));
        Assert.Throws<DominioException>(() => efectivo.CambiarTipo(MetodoPago.Tarjeta));

        Assert.True(FormaPago.PermiteVarias(MetodoPago.Transferencia));
        Assert.False(FormaPago.PermiteVarias(MetodoPago.Credito));
        // Datos anteriores al catálogo (sin forma) se atribuyen a la forma base del tipo.
        Assert.Equal(FormaPago.IdBase(MetodoPago.Cheque), FormaPago.FormaDe(null, MetodoPago.Cheque));
    }

    [Fact]
    public void El_cuadre_separa_dos_formas_de_tarjeta()
    {
        var visa = Guid.CreateVersion7();
        var amex = Guid.CreateVersion7();
        var cuadre = CuadreTurno.Calcular(
            fondoInicial: 1000m,
            cantidadVentas: 3,
            totalVendido: 4500m,
            pagosBrutos:
            [
                new CobroPorMetodo(MetodoPago.Efectivo, 1, 1200m),
                new CobroPorMetodo(MetodoPago.Tarjeta, 1, 2000m, visa, "Tarjeta Visa/MC"),
                new CobroPorMetodo(MetodoPago.Tarjeta, 1, 1500m, amex, "Tarjeta AMEX"),
            ],
            cambioEntregado: 200m,
            movimientos: [],
            abonosOtrosMetodos: [new CobroPorMetodo(MetodoPago.Tarjeta, 1, 300m, visa, "Tarjeta Visa/MC")]);

        Assert.Equal(2300m, cuadre.EsperadoDe(visa));
        Assert.Equal(1500m, cuadre.EsperadoDe(amex));
        Assert.Equal(3800m, cuadre.EsperadoDe(MetodoPago.Tarjeta));
        Assert.Equal(2000m, cuadre.EfectivoEsperado);
        Assert.Equal(["Tarjeta AMEX", "Tarjeta Visa/MC"], cuadre.FormasACuadrar().Select(f => f.Nombre));

        // Cierre ciego y cuadre por forma: AMEX cuadra, a Visa le faltan 100.
        var turno = new Turno(Terminal, Usuario, "cajero", "Juan Pérez", 1000m, DateTimeOffset.UtcNow);
        turno.Cerrar(2000m, 4500m, [],
        [
            new DeclaracionCuadre(MetodoPago.Efectivo, 2000m, 2000m, FormaPago.IdBase(MetodoPago.Efectivo), "Efectivo"),
            new DeclaracionCuadre(MetodoPago.Tarjeta, 2300m, 2200m, visa, "Tarjeta Visa/MC"),
            new DeclaracionCuadre(MetodoPago.Tarjeta, 1500m, 1500m, amex, "Tarjeta AMEX"),
        ], "cajero", DateTimeOffset.UtcNow);

        Assert.Throws<DominioException>(() =>
            turno.Cuadrar([(FormaPago.IdBase(MetodoPago.Efectivo), 2000m), (visa, 2200m), (amex, 1500m)], Tolerancias, null, "encargado", DateTimeOffset.UtcNow));
        turno.Cuadrar([(FormaPago.IdBase(MetodoPago.Efectivo), 2000m), (visa, 2200m), (amex, 1500m)], Tolerancias, "Voucher perdido", "encargado", DateTimeOffset.UtcNow);

        Assert.Equal(-100m, turno.CuadreMetodos.Single(m => m.Forma == visa).Diferencia);
        Assert.Equal(0m, turno.CuadreMetodos.Single(m => m.Forma == amex).Diferencia);
        Assert.Equal("Tarjeta AMEX", turno.CuadreMetodos.Single(m => m.Forma == amex).NombreForma);
    }

    [Fact]
    public void El_cuadre_dentro_de_la_tolerancia_no_requiere_motivo()
    {
        var turno = new Turno(Terminal, Usuario, "cajero", "Juan Pérez", 1000m, DateTimeOffset.UtcNow);
        turno.Cerrar(1000m, 0m, [], [new DeclaracionCuadre(MetodoPago.Efectivo, 1000m, 980m)], "cajero", DateTimeOffset.UtcNow);

        turno.Cuadrar([(MetodoPago.Efectivo, 980m)], Tolerancias, null, "encargado", DateTimeOffset.UtcNow);

        Assert.Equal(EstadoTurno.Cuadrado, turno.Estado);
        Assert.Equal(-20m, turno.Diferencia);
        Assert.Empty(turno.Denominaciones);
    }

    [Fact]
    public void Movimiento_de_caja_y_turno_validan_montos()
    {
        Assert.Throws<DominioException>(() => new Turno(Terminal, Usuario, "cajero", "Juan", -1m, DateTimeOffset.UtcNow));
        Assert.Throws<DominioException>(() => new MovimientoCaja(TurnoId, Terminal, TipoMovimientoCaja.Retiro, 0m, "Retiro", "cajero", null, DateTimeOffset.UtcNow));
        Assert.Throws<DominioException>(() => new MovimientoCaja(TurnoId, Terminal, TipoMovimientoCaja.Retiro, 10m, " ", "cajero", null, DateTimeOffset.UtcNow));
        Assert.True(TiposMovimientoCaja.RestaEfectivo(TipoMovimientoCaja.Salida));
        Assert.False(TiposMovimientoCaja.RestaEfectivo(TipoMovimientoCaja.Entrada));
    }

    [Fact]
    public void Tarjeta_transferencia_y_cheque_exigen_referencia()
    {
        Assert.Equal("Escriba el número de cheque.", MetodosPago.FaltaReferencia(MetodoPago.Cheque, " "));
        Assert.NotNull(MetodosPago.FaltaReferencia(MetodoPago.Tarjeta, null));
        Assert.NotNull(MetodosPago.FaltaReferencia(MetodoPago.Transferencia, ""));
        Assert.Null(MetodosPago.FaltaReferencia(MetodoPago.Cheque, "CK-100"));
        Assert.Null(MetodosPago.FaltaReferencia(MetodoPago.Efectivo, null));
        Assert.Equal("Número de cheque *", MetodosPago.EtiquetaReferencia(MetodoPago.Cheque));
    }
}
