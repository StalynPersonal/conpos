using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Dominio.Ventas;

public enum MetodoPago
{
    Efectivo = 1,
    Tarjeta = 2,
    Transferencia = 3,
    Cheque = 4,

    /// <summary>Venta a crédito: genera una cuenta por cobrar del cliente.</summary>
    Credito = 5,

    /// <summary>
    /// Nota de crédito (E34) de una devolución, usada como pago. La referencia es su e-NCF; no da cambio y no
    /// puede pasar de lo que le queda disponible (lo valida la caja).
    /// </summary>
    NotaCredito = 6,

    /// <summary>
    /// Canje de puntos de fidelidad del cliente registrado. La referencia dice cuántos puntos ("45 puntos"); no da
    /// cambio y no gana puntos. Que el cliente tenga los puntos lo valida la caja (como la nota de crédito).
    /// </summary>
    Puntos = 7,
}

public enum FormatoImpresion
{
    Termica80 = 1,

    /// <summary>No se imprime: se guarda un PDF.</summary>
    NoImprimir = 3,
}

public static class MetodosPago
{
    public static string Nombre(MetodoPago metodo) => metodo switch
    {
        MetodoPago.Efectivo => "Efectivo",
        MetodoPago.Tarjeta => "Tarjeta",
        MetodoPago.Transferencia => "Transferencia",
        MetodoPago.Cheque => "Cheque",
        MetodoPago.Credito => "Crédito",
        MetodoPago.NotaCredito => "Nota de crédito",
        MetodoPago.Puntos => "Puntos",
        _ => metodo.ToString(),
    };

    /// <summary>
    /// Tarjeta, transferencia y cheque exigen el número de aprobación, referencia o cheque al cobrar en la caja. La regla vive en la
    /// caja (no en <c>Venta.Registrar</c>) para no rechazar al sincronizar ventas viejas que se cobraron sin ella.
    /// </summary>
    public static bool ExigeReferencia(MetodoPago metodo) => metodo is MetodoPago.Tarjeta or MetodoPago.Transferencia or MetodoPago.Cheque;

    /// <summary>Etiqueta del campo de referencia en la caja (con * si es obligatoria).</summary>
    public static string EtiquetaReferencia(MetodoPago metodo) => metodo switch
    {
        MetodoPago.Tarjeta => "Aprobación *",
        MetodoPago.Transferencia => "Referencia *",
        MetodoPago.Cheque => "Número de cheque *",
        _ => "Referencia / número",
    };

    /// <summary>Mensaje para el cajero si falta la referencia de un pago con tarjeta, transferencia o cheque; null si está bien.</summary>
    public static string? FaltaReferencia(MetodoPago metodo, string? referencia) =>
        ExigeReferencia(metodo) && string.IsNullOrWhiteSpace(referencia)
            ? $"Escriba el número de {metodo switch { MetodoPago.Tarjeta => "aprobación de la tarjeta", MetodoPago.Cheque => "cheque", _ => "referencia de la transferencia" }}."
            : null;
}

/// <param name="Importe">Cantidad × precio de la unidad vendida, con ITBIS y antes del descuento.</param>
/// <param name="AutorizadoPor">Supervisor que autorizó el descuento, si hizo falta.</param>
/// <param name="ListaPrecioId">Lista de precios que se aplicó (detalle, mayorista...), para los reportes.</param>
/// <param name="DescuentoPromocion">Descuento en monto de la promoción de línea (fase 15). El descuento manual se calcula
/// sobre el importe ya rebajado.</param>
/// <param name="DescuentoFactura">Parte de esta línea en el descuento de la promoción por monto de factura.</param>
public sealed record DatosLineaVenta(
    Guid Id,
    Guid ProductoId,
    string Codigo,
    string Descripcion,
    Guid UnidadId,
    string Unidad,
    decimal Cantidad,
    decimal CantidadBase,
    decimal PrecioUnitario,
    decimal Importe,
    decimal DescuentoPorcentaje,
    TasaItbis TasaItbis,
    string? Etiqueta,
    string? AutorizadoPor,
    Guid? ListaPrecioId = null,
    decimal DescuentoPromocion = 0,
    Guid? PromocionId = null,
    string? PromocionNombre = null,
    decimal DescuentoFactura = 0,
    bool EsServicio = false);

/// <param name="FormaPagoId">Forma del catálogo; sin ella se atribuye a la forma base del tipo.</param>
public sealed record DatosPago(MetodoPago Metodo, decimal Monto, string? Referencia, Guid? FormaPagoId = null, string? FormaPagoNombre = null);

public sealed record ClienteVenta(string Nombre, string? Documento)
{
    public const string ConsumidorFinal = "Consumidor final";

    public static ClienteVenta Consumidor { get; } = new(ConsumidorFinal, null);
}

/// <summary>
/// Venta hecha en una caja. Es inmutable una vez registrada: los errores se corrigen con una
/// devolución (nota de crédito, fase 10). Guarda una copia de precio, descripción e ITBIS de cada
/// línea, así un cambio posterior del catálogo no la altera.
/// </summary>
public sealed class Venta : BaseEntity, INoAuditable
{
    public const string DocumentoInvalido = "El RNC debe tener 9 dígitos o la cédula 11.";

    private readonly List<LineaVenta> _lineas = [];
    private readonly List<PagoVenta> _pagos = [];

    private Venta() { }

    private Venta(Guid id) : base(id) { }

    public Guid TerminalId { get; private set; }
    public int NumeroCaja { get; private set; }

    /// <summary>Prefijo "{códigoSucursal}{nºcaja}" del número de factura (ej. 0101); vacío en ventas anteriores.</summary>
    public string? CodigoCaja { get; private set; }

    public Guid TurnoId { get; private set; }

    /// <summary>Número consecutivo de la venta en esta caja (sin huecos).</summary>
    public long Numero { get; private set; }

    public DateTimeOffset Fecha { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public string ClienteNombre { get; private set; } = string.Empty;
    public string? ClienteDocumento { get; private set; }
    public TipoComprobanteFiscal TipoComprobante { get; private set; }

    /// <summary>Cliente registrado (obligatorio para vender a crédito).</summary>
    public Guid? ClienteId { get; private set; }

    /// <summary>Parte del total que queda a crédito (cuenta por cobrar).</summary>
    public decimal MontoCredito { get; private set; }

    /// <summary>Fecha límite de pago de la parte a crédito.</summary>
    public DateOnly? FechaLimitePago { get; private set; }

    /// <summary>Cotización de la que salió la venta.</summary>
    public Guid? CotizacionId { get; private set; }

    /// <summary>e-NCF tomado de la secuencia asignada a la caja, en la misma transacción que la venta.</summary>
    public string? ENcf { get; private set; }

    /// <summary>Vencimiento de la secuencia del e-NCF (va en el XML y en la representación impresa).</summary>
    public DateOnly? ENcfVence { get; private set; }

    /// <summary>Promoción por monto de factura aplicada (su descuento va repartido en las líneas).</summary>
    public Guid? PromocionFacturaId { get; private set; }

    public string? PromocionFacturaNombre { get; private set; }

    /// <summary>Lo que el cliente se ahorró por promociones (de línea y de factura).</summary>
    public decimal AhorroPromociones => _lineas.Sum(l => l.DescuentoPromocion + l.DescuentoFactura);

    /// <summary>Suma de las bases imponibles (sin ITBIS, después del descuento).</summary>
    public decimal Subtotal { get; private set; }

    public decimal Descuento { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total { get; private set; }

    /// <summary>Efectivo devuelto al cliente.</summary>
    public decimal Cambio { get; private set; }

    /// <summary>Puntos de fidelidad que ganó el cliente con lo pagado al contado (lo a crédito gana con los abonos).</summary>
    public int PuntosGanados { get; private set; }

    /// <summary>Parte del total (0 a 1) que acumula puntos: sin los productos que no dan puntos. La usa la cuenta por cobrar.</summary>
    public decimal PorcentajePuntos { get; private set; } = 1m;

    /// <summary>Puntos de fidelidad que el cliente canjeó como pago en esta venta (forma de pago Puntos).</summary>
    public int PuntosCanjeados { get; private set; }

    /// <summary>Lo pagado con puntos (no gana puntos).</summary>
    public decimal MontoPuntos => _pagos.Where(p => p.Metodo == MetodoPago.Puntos).Sum(p => p.Monto);

    /// <summary>Los calcula la caja (programa de puntos, productos que acumulan) y viajan con la venta.</summary>
    public void AsignarPuntos(int puntos, decimal porcentaje, int canjeados = 0)
    {
        if (puntos < 0 || canjeados < 0 || porcentaje is < 0 or > 1)
        {
            throw new DominioException("Los puntos de la venta no son válidos.");
        }

        if ((puntos > 0 || canjeados > 0) && ClienteId is null)
        {
            throw new DominioException("Solo un cliente registrado gana o canjea puntos.");
        }

        if ((canjeados > 0) != (MontoPuntos > 0))
        {
            throw new DominioException("Los puntos canjeados no coinciden con el pago con puntos.");
        }

        PuntosGanados = puntos;
        PorcentajePuntos = porcentaje;
        PuntosCanjeados = canjeados;
    }

    public IReadOnlyCollection<LineaVenta> Lineas => _lineas;
    public IReadOnlyCollection<PagoVenta> Pagos => _pagos;

    public string NumeroTexto => CodigoCaja is { Length: > 0 } prefijo ? FormatearNumero(prefijo, Numero) : FormatearNumero(NumeroCaja, Numero);

    public decimal CantidadArticulos => _lineas.Sum(l => l.Cantidad);

    public bool EsCredito => MontoCredito > 0;

    /// <summary>Base e ITBIS por tasa del documento (los mismos montos del e-CF).</summary>
    public IReadOnlyList<DesgloseTasa> DesgloseItbis => Catalogo.Itbis.DesglosarDocumento(_lineas.Select(l => (l.Total, l.TasaItbis)));

    public static string FormatearNumero(int numeroCaja, long numero) => $"FAC-C{numeroCaja}-{numero:D6}";

    /// <summary>Número de factura con el código de caja de la sucursal (p. ej. FAC-0101-000326). Lo usa también la vista previa del POS.</summary>
    public static string FormatearNumero(string codigoCaja, long numero) => $"FAC-{codigoCaja}-{numero:D6}";

    public static Venta Registrar(
        Guid id,
        Guid terminalId,
        int numeroCaja,
        Guid turnoId,
        long numero,
        DateTimeOffset fecha,
        Guid usuarioId,
        string usuario,
        ClienteVenta cliente,
        TipoComprobanteFiscal tipoComprobante,
        IReadOnlyCollection<DatosLineaVenta> lineas,
        IReadOnlyCollection<DatosPago> pagos,
        Guid? clienteId = null,
        int diasCredito = 0,
        Guid? cotizacionId = null,
        Guid? promocionFacturaId = null,
        string? promocionFacturaNombre = null,
        string? codigoCaja = null)
    {
        if (numero < 1)
        {
            throw new DominioException("El número de la venta debe ser mayor que cero.");
        }

        if (lineas.Count == 0)
        {
            throw new DominioException("La venta no tiene artículos.");
        }

        var venta = new Venta(id)
        {
            TerminalId = Guardia.Id(terminalId, "La caja"),
            NumeroCaja = numeroCaja,
            CodigoCaja = Guardia.TextoOpcional(codigoCaja, "El código de caja", 4),
            TurnoId = Guardia.Id(turnoId, "El turno"),
            Numero = numero,
            Fecha = fecha,
            UsuarioId = Guardia.Id(usuarioId, "El usuario"),
            Usuario = Guardia.Texto(usuario, "El usuario", 50),
            ClienteId = clienteId == Guid.Empty ? null : clienteId,
            CotizacionId = cotizacionId == Guid.Empty ? null : cotizacionId,
            PromocionFacturaId = promocionFacturaId == Guid.Empty ? null : promocionFacturaId,
            PromocionFacturaNombre = Guardia.TextoOpcional(promocionFacturaNombre, "La promoción", 60),
        };

        venta.EstablecerCliente(cliente, tipoComprobante);

        // El régimen especial (E44) es exento: no lleva ITBIS. Cada línea se cobra por su base (se le
        // quita el ITBIS, que los precios de ConPOS incluyen) y se reporta exenta.
        var exento = venta.TipoComprobante == TipoComprobanteFiscal.RegimenesEspeciales;
        var orden = 1;
        foreach (var datos in lineas)
        {
            venta._lineas.Add(new LineaVenta(venta.Id, orden++, datos, exento));
        }

        venta.Descuento = venta._lineas.Sum(l => l.Descuento);
        var desglose = venta.DesgloseItbis;
        venta.Subtotal = desglose.Sum(d => d.BaseImponible);
        venta.Itbis = desglose.Sum(d => d.Itbis);
        venta.Total = venta._lineas.Sum(l => l.Total);

        venta.RegistrarPagos(pagos);
        if (venta.EsCredito)
        {
            venta.FechaLimitePago = HoraDominicana.Fecha(fecha).AddDays(Math.Max(0, diasCredito));
        }

        return venta;
    }

    /// <summary>Asigna el e-NCF: debe ser del mismo tipo de comprobante que la venta y se asigna una sola vez.</summary>
    public void AsignarENcf(string encf, DateOnly vence)
    {
        if (ENcf is not null)
        {
            throw new DominioException("La venta ya tiene e-NCF.");
        }

        if (!NumeroENcf.TryLeer(encf, out var tipo, out _))
        {
            throw new DominioException($"El e-NCF '{encf}' no tiene un formato válido.");
        }

        if (tipo != TipoComprobante)
        {
            throw new DominioException($"El e-NCF {encf} no corresponde al tipo de comprobante de la venta ({TiposComprobante.Codigo(TipoComprobante)}).");
        }

        ENcf = encf;
        ENcfVence = vence;
    }

    /// <summary>Normaliza un RNC o cédula: quita guiones y espacios. Devuelve null si está vacío.</summary>
    public static string? NormalizarDocumento(string? documento)
    {
        if (string.IsNullOrWhiteSpace(documento))
        {
            return null;
        }

        var limpio = new string(documento.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        return limpio.All(char.IsAsciiDigit) && limpio.Length is 9 or 11
            ? limpio
            : throw new DominioException(DocumentoInvalido);
    }

    private void EstablecerCliente(ClienteVenta cliente, TipoComprobanteFiscal tipo)
    {
        if (tipo is not (TipoComprobanteFiscal.Consumo or TipoComprobanteFiscal.CreditoFiscal
            or TipoComprobanteFiscal.RegimenesEspeciales or TipoComprobanteFiscal.Gubernamental))
        {
            throw new DominioException("En la caja solo se emiten comprobantes de consumo (E32), crédito fiscal (E31), regímenes especiales (E44) o gubernamental (E45).");
        }

        var documento = NormalizarDocumento(cliente.Documento);
        if (tipo != TipoComprobanteFiscal.Consumo && documento is null)
        {
            throw new DominioException("El comprobante de crédito fiscal, regímenes especiales o gubernamental requiere el RNC o la cédula del cliente.");
        }

        ClienteNombre = string.IsNullOrWhiteSpace(cliente.Nombre)
            ? ClienteVenta.ConsumidorFinal
            : Guardia.Texto(cliente.Nombre, "El nombre del cliente", 150);
        ClienteDocumento = documento;
        TipoComprobante = tipo;
    }

    private void RegistrarPagos(IReadOnlyCollection<DatosPago> pagos)
    {
        if (pagos.Count == 0)
        {
            throw new DominioException("Indique al menos una forma de pago.");
        }

        if (pagos.Any(p => p.Monto <= 0))
        {
            throw new DominioException("Cada pago debe tener un monto mayor que cero.");
        }

        if (pagos.Any(p => p.Metodo == MetodoPago.Credito) && ClienteId is null)
        {
            throw new DominioException("Para vender a crédito seleccione un cliente registrado.");
        }

        if (pagos.Any(p => p.Metodo == MetodoPago.Puntos) && ClienteId is null)
        {
            throw new DominioException("Para pagar con puntos seleccione un cliente registrado.");
        }

        if (pagos.Any(p => !Enum.IsDefined(p.Metodo)))
        {
            throw new DominioException("Forma de pago no reconocida.");
        }

        if (pagos.Any(p => p.Metodo == MetodoPago.NotaCredito
            && !(NumeroENcf.TryLeer(p.Referencia, out var tipo, out _) && tipo == TipoComprobanteFiscal.NotaCredito)))
        {
            throw new DominioException("Indique el e-NCF de la nota de crédito (E34...) con que se paga.");
        }

        var sinEfectivo = pagos.Where(p => p.Metodo != MetodoPago.Efectivo).Sum(p => p.Monto);
        if (sinEfectivo > Total)
        {
            throw new DominioException("Los pagos con tarjeta, transferencia, cheque, crédito, nota de crédito o puntos no pueden superar el total: solo el efectivo da cambio.");
        }

        var recibido = pagos.Sum(p => p.Monto);
        if (recibido < Total)
        {
            throw new DominioException($"Falta cobrar RD$ {Total - recibido:N2}.");
        }

        foreach (var pago in pagos)
        {
            _pagos.Add(new PagoVenta(Id, pago));
        }

        Cambio = recibido - Total;
        MontoCredito = pagos.Where(p => p.Metodo == MetodoPago.Credito).Sum(p => p.Monto);
    }
}

public sealed class LineaVenta : BaseEntity, INoAuditable
{
    private LineaVenta() { }

    internal LineaVenta(Guid ventaId, int orden, DatosLineaVenta datos, bool exento = false) : base(datos.Id)
    {
        if (datos.Cantidad <= 0 || datos.CantidadBase <= 0)
        {
            throw new DominioException("La cantidad debe ser mayor que cero.");
        }

        if (datos.PrecioUnitario < 0 || datos.Importe < 0)
        {
            throw new DominioException("El precio no puede ser negativo.");
        }

        if (datos.DescuentoPorcentaje is < 0 or > 100)
        {
            throw new DominioException("El descuento debe estar entre 0% y 100%.");
        }

        if (datos.DescuentoPromocion < 0 || datos.DescuentoFactura < 0 || datos.DescuentoPromocion + datos.DescuentoFactura > datos.Importe)
        {
            throw new DominioException("El descuento de la promoción no es válido para el importe de la línea.");
        }

        VentaId = ventaId;
        Orden = orden;
        ProductoId = Guardia.Id(datos.ProductoId, "El producto");
        Codigo = Guardia.Texto(datos.Codigo, "El código", 30);
        Descripcion = Guardia.Texto(datos.Descripcion, "La descripción", 200);
        UnidadId = Guardia.Id(datos.UnidadId, "La unidad");
        Unidad = Guardia.Texto(datos.Unidad, "La unidad", 10);
        Cantidad = datos.Cantidad;
        CantidadBase = datos.CantidadBase;
        DescuentoPorcentaje = datos.DescuentoPorcentaje;
        PromocionId = datos.DescuentoPromocion > 0 ? datos.PromocionId : null;
        PromocionNombre = datos.DescuentoPromocion > 0 ? Guardia.TextoOpcional(datos.PromocionNombre, "La promoción", 60) : null;

        // Montos con ITBIS (los precios de ConPOS lo incluyen, ADR 0006).
        var descuentoManualBruto = Montos.Redondear((datos.Importe - datos.DescuentoPromocion) * datos.DescuentoPorcentaje / 100m);
        var descuentoFacturaBruto = Math.Min(datos.DescuentoFactura, datos.Importe - datos.DescuentoPromocion - descuentoManualBruto);
        var totalBruto = datos.Importe - (datos.DescuentoPromocion + descuentoManualBruto + descuentoFacturaBruto);

        if (exento)
        {
            // Régimen especial (E44): se cobra la base (ITBIS quitado) y la línea se reporta exenta.
            decimal Base(decimal conItbis) => Catalogo.Itbis.Desglosar(conItbis, datos.TasaItbis).BaseImponible;
            PrecioUnitario = Base(datos.PrecioUnitario);
            Importe = Base(datos.Importe);
            DescuentoPromocion = Base(datos.DescuentoPromocion);
            DescuentoFactura = Base(descuentoFacturaBruto);
            Total = Base(totalBruto);
            Descuento = Importe - Total;
            DescuentoManual = Math.Max(0, Descuento - DescuentoPromocion - DescuentoFactura);
            TasaItbis = TasaItbis.Exento;
            BaseImponible = Total;
            Itbis = 0m;
        }
        else
        {
            PrecioUnitario = datos.PrecioUnitario;
            Importe = datos.Importe;
            DescuentoPromocion = datos.DescuentoPromocion;
            DescuentoManual = descuentoManualBruto;
            DescuentoFactura = descuentoFacturaBruto;
            Descuento = DescuentoPromocion + DescuentoManual + DescuentoFactura;
            Total = totalBruto;
            TasaItbis = datos.TasaItbis;
            (BaseImponible, Itbis) = Catalogo.Itbis.Desglosar(Total, datos.TasaItbis);
        }

        Etiqueta = Guardia.TextoOpcional(datos.Etiqueta, "La etiqueta", 50);
        AutorizadoPor = datos.AutorizadoPor;
        ListaPrecioId = datos.ListaPrecioId;
        EsServicio = datos.EsServicio;
    }

    public Guid VentaId { get; private set; }
    public int Orden { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Codigo { get; private set; } = string.Empty;
    public string Descripcion { get; private set; } = string.Empty;
    public Guid UnidadId { get; private set; }
    public string Unidad { get; private set; } = string.Empty;
    public decimal Cantidad { get; private set; }

    /// <summary>Cantidad en unidad base: la que sale del inventario.</summary>
    public decimal CantidadBase { get; private set; }

    /// <summary>Precio de la unidad vendida, con ITBIS.</summary>
    public decimal PrecioUnitario { get; private set; }

    public decimal Importe { get; private set; }
    public decimal DescuentoPorcentaje { get; private set; }

    /// <summary>Todos los descuentos: promoción de línea + manual + parte de la promoción de factura.</summary>
    public decimal Descuento { get; private set; }

    /// <summary>Descuento de la promoción de línea, en monto (fase 15).</summary>
    public decimal DescuentoPromocion { get; private set; }

    public Guid? PromocionId { get; private set; }
    public string? PromocionNombre { get; private set; }

    /// <summary>Descuento manual (porcentaje del cajero), sobre el importe ya rebajado por la promoción.</summary>
    public decimal DescuentoManual { get; private set; }

    /// <summary>Parte de esta línea en la promoción por monto de factura.</summary>
    public decimal DescuentoFactura { get; private set; }

    /// <summary>Importe menos descuento, con ITBIS.</summary>
    public decimal Total { get; private set; }

    public decimal BaseImponible { get; private set; }
    public decimal Itbis { get; private set; }
    public TasaItbis TasaItbis { get; private set; }

    /// <summary>Escalón de precio aplicado (ej. "Mayorista").</summary>
    public string? Etiqueta { get; private set; }

    /// <summary>Lista de precios aplicada; null en ventas anteriores a la fase 12.</summary>
    public Guid? ListaPrecioId { get; private set; }

    public string? AutorizadoPor { get; private set; }

    /// <summary>Si el producto era un servicio al venderse: no movió inventario y va como servicio en el e-CF.</summary>
    public bool EsServicio { get; private set; }
}

public sealed class PagoVenta : BaseEntity, INoAuditable
{
    private PagoVenta() { }

    internal PagoVenta(Guid ventaId, DatosPago datos)
    {
        VentaId = ventaId;
        Metodo = datos.Metodo;
        Monto = datos.Monto;
        Referencia = Guardia.TextoOpcional(datos.Referencia, "La referencia", 60);
        FormaPagoId = FormaPago.FormaDe(datos.FormaPagoId, datos.Metodo);
        FormaPagoNombre = Guardia.TextoOpcional(FormaPago.NombreDe(datos.FormaPagoNombre, datos.Metodo), "La forma de pago", FormaPago.LargoNombre);
    }

    public Guid VentaId { get; private set; }

    /// <summary>Tipo de la forma de pago (decide el comportamiento, el código del e-CF y la columna del 607).</summary>
    public MetodoPago Metodo { get; private set; }

    /// <summary>Forma del catálogo con que se pagó. Null en pagos anteriores al catálogo (= forma base del tipo).</summary>
    public Guid? FormaPagoId { get; private set; }

    /// <summary>Nombre de la forma al momento del pago (no cambia si luego se renombra en el catálogo).</summary>
    public string? FormaPagoNombre { get; private set; }

    /// <summary>Lo entregado con este método. En efectivo puede superar lo que falta: la diferencia es el cambio.</summary>
    public decimal Monto { get; private set; }

    public string? Referencia { get; private set; }
}
