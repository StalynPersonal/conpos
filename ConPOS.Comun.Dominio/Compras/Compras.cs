using System.Text.RegularExpressions;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Compras;

/// <summary>
/// Tipo de bienes y servicios comprados del formato 606 de la DGII (verificar la tabla vigente, ADR 0013).
/// </summary>
public static class TiposBienServicio
{
    public const int CostoDeVenta = 9;

    public static IReadOnlyDictionary<int, string> Nombres { get; } = new Dictionary<int, string>
    {
        [1] = "01 · Gastos de personal",
        [2] = "02 · Gastos por trabajos, suministros y servicios",
        [3] = "03 · Arrendamientos",
        [4] = "04 · Gastos de activos fijos",
        [5] = "05 · Gastos de representación",
        [6] = "06 · Otras deducciones admitidas",
        [7] = "07 · Gastos financieros",
        [8] = "08 · Gastos extraordinarios",
        [9] = "09 · Compras y gastos que forman parte del costo de venta",
        [10] = "10 · Adquisiciones de activos",
        [11] = "11 · Gastos de seguros",
    };

    public static int Validar(int tipo) =>
        Nombres.ContainsKey(tipo) ? tipo : throw new DominioException("Tipo de bien o servicio (606) no reconocido.");
}

/// <summary>Opción de retención de ISR para un suplidor informal: código del 606 y porcentaje que se propone.</summary>
public sealed record OpcionRetencionIsr(string Nombre, int? Codigo, decimal Porcentaje);

/// <summary>
/// Tipos de retención de ISR del formato 606 (instructivo de la DGII) y los porcentajes que se proponen al retener a un
/// suplidor informal (tabla "Retenciones ISR-ITBIS" de la DGII, dic. 2026). El porcentaje siempre se puede cambiar.
/// </summary>
public static class TiposRetencionIsr
{
    public static IReadOnlyDictionary<int, string> Nombres { get; } = new Dictionary<int, string>
    {
        [1] = "Alquileres",
        [2] = "Honorarios por servicios",
        [3] = "Otras rentas",
        [4] = "Otras rentas (rentas presuntas)",
        [5] = "Intereses pagados a personas jurídicas residentes",
        [6] = "Intereses pagados a personas físicas residentes",
        [7] = "Retención por proveedores del Estado",
        [8] = "Juegos telefónicos",
        [9] = "Ganadería bovina",
    };

    /// <summary>Lo que se ofrece al recibir de un informal (servicios técnicos usan el código 2 con 3 %).</summary>
    public static IReadOnlyList<OpcionRetencionIsr> Opciones { get; } =
    [
        new("Sin retención de ISR", null, 0m),
        new("1 · Alquileres", 1, 15m),
        new("2 · Honorarios por servicios", 2, 15m),
        new("2 · Servicios técnicos", 2, 3m),
        new("3 · Otras rentas", 3, 15m),
        new("4 · Otras rentas (rentas presuntas)", 4, 3m),
    ];

    /// <summary>Lo que se propone a un informal sin retención definida en su ficha.</summary>
    public static OpcionRetencionIsr Predeterminada => Opciones[2];

    /// <summary>La opción que corresponde a un tipo y porcentaje guardados (la del mismo código y porcentaje, o la primera del código).</summary>
    public static OpcionRetencionIsr Opcion(int? codigo, decimal porcentaje) =>
        Opciones.FirstOrDefault(o => o.Codigo == codigo && o.Porcentaje == porcentaje)
        ?? Opciones.FirstOrDefault(o => o.Codigo == codigo)
        ?? Predeterminada;

    /// <summary>
    /// Valida el par tipo/porcentaje. Sin porcentaje no hay tipo; con porcentaje el tipo es obligatorio
    /// (si no se indica se usa 3, otras rentas, como se hacía antes de poder elegirlo).
    /// </summary>
    public static (int? Tipo, decimal Porcentaje) Validar(int? tipo, decimal porcentaje)
    {
        if (porcentaje is < 0 or > 100)
        {
            throw new DominioException("El porcentaje de ISR retenido debe estar entre 0 y 100.");
        }

        if (porcentaje == 0)
        {
            return (null, 0m);
        }

        tipo ??= 3;
        return Nombres.ContainsKey(tipo.Value) ? (tipo, porcentaje) : throw new DominioException("Tipo de retención de ISR (606) no reconocido.");
    }
}

/// <summary>Comprobante que respalda una compra o un gasto.</summary>
public enum ComprobanteCompra
{
    /// <summary>El suplidor entregó su NCF o e-NCF.</summary>
    DelSuplidor = 1,

    /// <summary>Suplidor informal: la empresa emite un comprobante de compras (E41).</summary>
    CompraE41 = 2,

    /// <summary>Gasto menor sin comprobante del proveedor: la empresa emite un E43.</summary>
    GastoMenorE43 = 3,

    /// <summary>Sin comprobante fiscal (no deducible).</summary>
    Ninguno = 4,
}

public static partial class FormatoNcf
{
    /// <summary>NCF tradicional (B01…, 11 caracteres) o e-NCF (E31…, 13 caracteres).</summary>
    public static string? Normalizar(string? ncf)
    {
        if (string.IsNullOrWhiteSpace(ncf))
        {
            return null;
        }

        var limpio = ncf.Trim().ToUpperInvariant().Replace("-", string.Empty);
        return Patron().IsMatch(limpio) ? limpio : throw new DominioException($"El NCF \"{ncf}\" no tiene un formato válido (B0100000001 o E310000000001).");
    }

    [GeneratedRegex(@"^(B\d{10}|E\d{12})$")]
    private static partial Regex Patron();
}

/// <summary>Suplidor (proveedor de mercancía o servicios).</summary>
/// <summary>Suplidor. Se replica a las cajas (nombre y documento) para el pago en efectivo desde la caja.</summary>
/// <summary>Para qué se usa el suplidor: a quién se le compra mercancía, a quién se le pagan gastos, o las dos cosas.</summary>
public enum TipoSuplidor
{
    Mercancia = 1,
    Gastos = 2,
    Ambos = 3,
}

public sealed class Suplidor : EntidadSincronizable
{
    private Suplidor() { }

    private Suplidor(Guid id) : base(id) { }

    /// <summary>Copia en la caja de un suplidor del servidor (solo lo necesario para pagarle).</summary>
    public static Suplidor Replicar(Guid id, string nombre, string? documento, bool activo, long version, bool eliminado)
    {
        var suplidor = new Suplidor(id) { Nombre = nombre, Documento = documento, Activo = activo };
        suplidor.EstablecerVersionReplicada(version, eliminado);
        return suplidor;
    }

    public Suplidor(string nombre, string? documento, bool informal)
    {
        Actualizar(nombre, documento, null, null, null, 0, informal, true);
    }

    public string Nombre { get; private set; } = string.Empty;
    public string? Documento { get; private set; }
    public string? Telefono { get; private set; }
    public string? Correo { get; private set; }
    public string? Direccion { get; private set; }

    /// <summary>Plazo de pago habitual de sus facturas a crédito.</summary>
    public int DiasCredito { get; private set; }

    /// <summary>Persona física sin comprobantes: sus compras se respaldan con un E41 emitido por la empresa.</summary>
    public bool Informal { get; private set; }

    public bool Activo { get; private set; }

    /// <summary>Mercancía (compras), Gastos o Ambos. Los que ya existían quedan como Mercancía.</summary>
    public TipoSuplidor Tipo { get; private set; } = TipoSuplidor.Mercancia;

    /// <summary>Se le puede comprar mercancía (órdenes de compra y recepciones).</summary>
    public bool EsDeMercancia => Tipo != TipoSuplidor.Gastos;

    /// <summary>Se le pueden registrar gastos (y deberle un gasto a crédito).</summary>
    public bool EsDeGastos => Tipo != TipoSuplidor.Mercancia;

    /// <summary>Define el tipo. El suplidor informal (E41) es de compras: uno solo de gastos no puede serlo.</summary>
    public void DefinirTipo(TipoSuplidor tipo)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new DominioException("Elija si el suplidor es de mercancía, de gastos o de ambos.");
        }

        if (tipo == TipoSuplidor.Gastos && Informal)
        {
            throw new DominioException("Un suplidor solo de gastos no puede ser informal: el E41 es para compras de mercancía.");
        }

        Tipo = tipo;
    }

    /// <summary>Retención de ISR que se propone al recibirle con E41 (código del 606); null si no se define o no es informal.</summary>
    public int? TipoRetencionIsr { get; private set; }

    /// <summary>Porcentaje de ISR que se propone retenerle (0 = sin retención o no definido).</summary>
    public decimal PorcentajeIsr { get; private set; }

    /// <summary>Retención de ISR por defecto (solo para informales; a un formal se le borra).</summary>
    public void DefinirRetencionIsr(int? tipo, decimal porcentaje) =>
        (TipoRetencionIsr, PorcentajeIsr) = Informal ? TiposRetencionIsr.Validar(tipo, porcentaje) : (null, 0m);

    public void Actualizar(string nombre, string? documento, string? telefono, string? correo, string? direccion, int diasCredito, bool informal, bool activo)
    {
        var normalizado = Venta.NormalizarDocumento(documento);
        if (informal && normalizado is null)
        {
            throw new DominioException("Para emitirle un comprobante de compras (E41) el suplidor informal necesita su cédula o RNC.");
        }

        if (diasCredito is < 0 or > 365)
        {
            throw new DominioException("El plazo de crédito debe estar entre 0 y 365 días.");
        }

        Nombre = Guardia.Texto(nombre, "El nombre del suplidor", 150);
        Documento = normalizado;
        Telefono = Guardia.TextoOpcional(telefono, "El teléfono", 30);
        Correo = Guardia.TextoOpcional(correo, "El correo", 100);
        Direccion = Guardia.TextoOpcional(direccion, "La dirección", 200);
        DiasCredito = diasCredito;
        Informal = informal;
        Activo = activo;
        if (!informal)
        {
            (TipoRetencionIsr, PorcentajeIsr) = (null, 0m);
        }
    }
}

public enum EstadoOrdenCompra
{
    Pendiente = 1,
    Parcial = 2,
    Recibida = 3,
    Cancelada = 4,
}

public sealed record DatosLineaOrden(Guid ProductoId, string Codigo, string Descripcion, decimal Cantidad, decimal CostoEsperado);

/// <summary>Orden de compra al suplidor (flujo 3.16). Se recibe total o parcialmente.</summary>
public sealed class OrdenCompra : EntidadAuditable
{
    private readonly List<LineaOrdenCompra> _lineas = [];

    private OrdenCompra() { }

    public OrdenCompra(long numero, Guid suplidorId, Guid almacenId, DateTimeOffset fecha, string? notas,
        CondicionPago condicion, int tipoBienServicio, IReadOnlyCollection<DatosLineaOrden> lineas)
    {
        if (lineas.Count == 0)
        {
            throw new DominioException("La orden de compra no tiene artículos.");
        }

        Numero = numero;
        SuplidorId = Guardia.Id(suplidorId, "El suplidor");
        AlmacenId = Guardia.Id(almacenId, "El almacén");
        Fecha = fecha;
        Notas = Guardia.TextoOpcional(notas, "Las notas", 300);
        Estado = EstadoOrdenCompra.Pendiente;
        Condicion = Enum.IsDefined(condicion) ? condicion : throw new DominioException("La condición de pago no es válida.");
        TipoBienServicio = TiposBienServicio.Validar(tipoBienServicio);
        foreach (var linea in lineas.GroupBy(l => l.ProductoId))
        {
            var primera = linea.First();
            _lineas.Add(new LineaOrdenCompra(Id, primera.ProductoId, primera.Codigo, primera.Descripcion, linea.Sum(l => l.Cantidad), primera.CostoEsperado));
        }
    }

    public long Numero { get; private set; }
    public Guid SuplidorId { get; private set; }
    public Guid AlmacenId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public string? Notas { get; private set; }
    public EstadoOrdenCompra Estado { get; private set; }

    /// <summary>Condición de pago esperada (contado/crédito). La recepción la hereda de la orden.</summary>
    public CondicionPago Condicion { get; private set; }

    /// <summary>Tipo de bien o servicio (606) esperado. La recepción lo hereda de la orden.</summary>
    public int TipoBienServicio { get; private set; }

    public IReadOnlyCollection<LineaOrdenCompra> Lineas => _lineas;

    public string NumeroTexto => $"OC-{Numero:D6}";

    public decimal TotalEsperado => _lineas.Sum(l => Montos.Redondear(l.Cantidad * l.CostoEsperado));

    /// <summary>Reemplaza suplidor, almacén, notas, condición, tipo 606 y líneas. Solo se permite mientras no se haya recibido nada (estado Pendiente).</summary>
    public void Editar(Guid suplidorId, Guid almacenId, string? notas, CondicionPago condicion, int tipoBienServicio, IReadOnlyCollection<DatosLineaOrden> lineas)
    {
        if (Estado != EstadoOrdenCompra.Pendiente)
        {
            var estado = Estado switch
            {
                EstadoOrdenCompra.Parcial => "ya tiene mercancía recibida",
                EstadoOrdenCompra.Recibida => "ya está recibida",
                _ => "está cancelada",
            };
            throw new DominioException($"La orden {NumeroTexto} {estado}: no se puede editar.");
        }

        if (lineas.Count == 0)
        {
            throw new DominioException("La orden de compra no tiene artículos.");
        }

        SuplidorId = Guardia.Id(suplidorId, "El suplidor");
        AlmacenId = Guardia.Id(almacenId, "El almacén");
        Notas = Guardia.TextoOpcional(notas, "Las notas", 300);
        Condicion = Enum.IsDefined(condicion) ? condicion : throw new DominioException("La condición de pago no es válida.");
        TipoBienServicio = TiposBienServicio.Validar(tipoBienServicio);
        _lineas.Clear();
        foreach (var linea in lineas.GroupBy(l => l.ProductoId))
        {
            var primera = linea.First();
            _lineas.Add(new LineaOrdenCompra(Id, primera.ProductoId, primera.Codigo, primera.Descripcion, linea.Sum(l => l.Cantidad), primera.CostoEsperado));
        }
    }

    public void RegistrarRecepcion(IReadOnlyDictionary<Guid, decimal> recibidoPorProducto)
    {
        if (Estado is EstadoOrdenCompra.Recibida or EstadoOrdenCompra.Cancelada)
        {
            throw new DominioException($"La orden {NumeroTexto} ya está {(Estado == EstadoOrdenCompra.Recibida ? "recibida" : "cancelada")}.");
        }

        foreach (var (productoId, cantidad) in recibidoPorProducto)
        {
            _lineas.FirstOrDefault(l => l.ProductoId == productoId)?.Recibir(cantidad);
        }

        Estado = _lineas.All(l => l.Pendiente <= 0) ? EstadoOrdenCompra.Recibida : EstadoOrdenCompra.Parcial;
    }

    public void Cancelar()
    {
        if (Estado == EstadoOrdenCompra.Recibida)
        {
            throw new DominioException("No se puede cancelar una orden ya recibida.");
        }

        Estado = EstadoOrdenCompra.Cancelada;
    }
}

public sealed class LineaOrdenCompra : BaseEntity, INoAuditable
{
    private LineaOrdenCompra() { }

    internal LineaOrdenCompra(Guid ordenId, Guid productoId, string codigo, string descripcion, decimal cantidad, decimal costoEsperado)
    {
        if (cantidad <= 0 || costoEsperado < 0)
        {
            throw new DominioException("La cantidad debe ser mayor que cero y el costo no puede ser negativo.");
        }

        OrdenCompraId = ordenId;
        ProductoId = Guardia.Id(productoId, "El producto");
        Codigo = Guardia.Texto(codigo, "El código", 30);
        Descripcion = Guardia.Texto(descripcion, "La descripción", 200);
        Cantidad = cantidad;
        CostoEsperado = costoEsperado;
    }

    public Guid OrdenCompraId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Codigo { get; private set; } = string.Empty;
    public string Descripcion { get; private set; } = string.Empty;
    public decimal Cantidad { get; private set; }
    public decimal CostoEsperado { get; private set; }
    public decimal Recibida { get; private set; }
    public decimal Pendiente => Cantidad - Recibida;

    internal void Recibir(decimal cantidad) => Recibida += Math.Max(0, cantidad);
}

public enum CondicionPago
{
    Contado = 1,
    Credito = 2,
}

/// <param name="CostoUnitario">Costo por unidad base, sin ITBIS.</param>
/// <param name="FechaVencimiento">Vencimiento del producto recibido (opcional, solo si aplica). Alimenta el reporte de próximos a vencer.</param>
public sealed record DatosLineaRecepcion(
    Guid ProductoId, string Codigo, string Descripcion, decimal Cantidad, decimal CostoUnitario, TasaItbis TasaItbis,
    DateOnly? FechaVencimiento = null);

/// <summary>Línea de una recepción próxima a vencer, con los datos de su recepción, para el reporte de vencimientos.</summary>
public sealed record LineaRecepcionPorVencer(
    Guid ProductoId, string Codigo, string Descripcion, DateOnly Vencimiento, decimal Cantidad,
    Guid SuplidorId, Guid AlmacenId, long NumeroRecepcion, DateTimeOffset FechaRecepcion, string? Referencia);

/// <summary>
/// Recepción de mercancía con la factura del suplidor (flujo 3.16). Da entrada al inventario al costo
/// (sin ITBIS), que recalcula el costo promedio. A crédito genera una cuenta por pagar.
/// </summary>
public sealed class RecepcionCompra : EntidadAuditable
{
    private readonly List<LineaRecepcion> _lineas = [];

    private RecepcionCompra() { }

    public static RecepcionCompra Registrar(
        long numero, Suplidor suplidor, Guid? ordenCompraId, Guid almacenId, DateTimeOffset fecha, ComprobanteCompra comprobante, string? ncfSuplidor,
        DateOnly fechaComprobante, CondicionPago condicion, DateOnly? vencimiento, int tipoBienServicio, decimal porcentajeIsrRetenido,
        string? diferenciaAutorizadaPor, string? motivoDiferencia, IReadOnlyCollection<DatosLineaRecepcion> lineas, string? referencia = null,
        int? tipoRetencionIsr = null)
    {
        if (lineas.Count == 0)
        {
            throw new DominioException("La recepción no tiene artículos.");
        }

        if (comprobante is ComprobanteCompra.GastoMenorE43)
        {
            throw new DominioException("El E43 es para gastos menores, no para compras de mercancía.");
        }

        var ncf = FormatoNcf.Normalizar(ncfSuplidor);
        if (comprobante == ComprobanteCompra.DelSuplidor && ncf is null)
        {
            throw new DominioException("Indique el NCF o e-NCF de la factura del suplidor.");
        }

        if (comprobante == ComprobanteCompra.CompraE41 && !suplidor.Informal)
        {
            throw new DominioException("El E41 solo se emite a suplidores informales.");
        }

        var (tipoIsr, porcentajeIsr) = TiposRetencionIsr.Validar(tipoRetencionIsr, porcentajeIsrRetenido);

        var recepcion = new RecepcionCompra
        {
            Numero = numero,
            SuplidorId = suplidor.Id,
            OrdenCompraId = ordenCompraId,
            AlmacenId = Guardia.Id(almacenId, "El almacén"),
            Fecha = fecha,
            Comprobante = comprobante,
            NcfSuplidor = comprobante == ComprobanteCompra.DelSuplidor ? ncf : null,
            FechaComprobante = fechaComprobante,
            Condicion = condicion,
            TipoBienServicio = TiposBienServicio.Validar(tipoBienServicio),
            DiferenciaAutorizadaPor = Guardia.TextoOpcional(diferenciaAutorizadaPor, "Quién autorizó", 100),
            MotivoDiferencia = Guardia.TextoOpcional(motivoDiferencia, "El motivo", 300),
            Referencia = Guardia.TextoOpcional(referencia, "La referencia", 60),
        };

        var orden = 1;
        foreach (var datos in lineas)
        {
            recepcion._lineas.Add(new LineaRecepcion(recepcion.Id, orden++, datos));
        }

        recepcion.Subtotal = recepcion._lineas.Sum(l => l.Subtotal);
        recepcion.Itbis = recepcion._lineas.Sum(l => l.Itbis);
        recepcion.Total = recepcion.Subtotal + recepcion.Itbis;

        // Al suplidor informal se le retiene el ITBIS completo y el ISR del tipo y porcentaje elegidos.
        if (comprobante == ComprobanteCompra.CompraE41)
        {
            recepcion.TipoRetencionIsr = tipoIsr;
            recepcion.PorcentajeIsrRetenido = porcentajeIsr;
            recepcion.ItbisRetenido = recepcion.Itbis;
            recepcion.IsrRetenido = recepcion._lineas.Sum(l => l.IsrRetenido(porcentajeIsr));
        }

        if (condicion == CondicionPago.Credito)
        {
            recepcion.Vencimiento = vencimiento ?? HoraDominicana.Fecha(fecha).AddDays(suplidor.DiasCredito);
        }

        return recepcion;
    }

    public long Numero { get; private set; }
    public Guid SuplidorId { get; private set; }
    public Guid? OrdenCompraId { get; private set; }
    public Guid AlmacenId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public ComprobanteCompra Comprobante { get; private set; }
    public string? NcfSuplidor { get; private set; }
    public DateOnly FechaComprobante { get; private set; }
    public CondicionPago Condicion { get; private set; }
    public DateOnly? Vencimiento { get; private set; }
    public int TipoBienServicio { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total { get; private set; }
    public decimal PorcentajeIsrRetenido { get; private set; }

    /// <summary>Tipo de retención de ISR del 606; null sin retención (las recepciones viejas con ISR se reportan con 3).</summary>
    public int? TipoRetencionIsr { get; private set; }

    public decimal ItbisRetenido { get; private set; }
    public decimal IsrRetenido { get; private set; }
    public string? DiferenciaAutorizadaPor { get; private set; }
    public string? MotivoDiferencia { get; private set; }

    /// <summary>Referencia libre de la recepción (número de conduce del suplidor, nota de remisión, etc.). Opcional.</summary>
    public string? Referencia { get; private set; }

    /// <summary>e-NCF del comprobante de compras (E41) que emitió la empresa.</summary>
    public string? ENcf { get; private set; }

    public IReadOnlyCollection<LineaRecepcion> Lineas => _lineas;

    /// <summary>Lo que se le paga al suplidor: total menos retenciones.</summary>
    public decimal APagar => Total - ItbisRetenido - IsrRetenido;

    public string NumeroTexto => $"RC-{Numero:D6}";

    public void AsignarENcf(string encf)
    {
        if (!NumeroENcf.TryLeer(encf, out var tipo, out _) || tipo != TipoComprobanteFiscal.Compras)
        {
            throw new DominioException("El e-NCF no es de comprobante de compras (E41).");
        }

        ENcf = encf;
    }
}

public sealed class LineaRecepcion : BaseEntity, INoAuditable
{
    private LineaRecepcion() { }

    internal LineaRecepcion(Guid recepcionId, int orden, DatosLineaRecepcion datos)
    {
        if (datos.Cantidad <= 0 || datos.CostoUnitario < 0)
        {
            throw new DominioException("La cantidad debe ser mayor que cero y el costo no puede ser negativo.");
        }

        RecepcionId = recepcionId;
        Orden = orden;
        ProductoId = Guardia.Id(datos.ProductoId, "El producto");
        Codigo = Guardia.Texto(datos.Codigo, "El código", 30);
        Descripcion = Guardia.Texto(datos.Descripcion, "La descripción", 200);
        Cantidad = datos.Cantidad;
        CostoUnitario = datos.CostoUnitario;
        TasaItbis = datos.TasaItbis;
        FechaVencimiento = datos.FechaVencimiento;
        Subtotal = Montos.Redondear(datos.Cantidad * datos.CostoUnitario);
        Itbis = Montos.Redondear(Subtotal * Catalogo.Itbis.Porcentaje(datos.TasaItbis) / 100m);
    }

    public Guid RecepcionId { get; private set; }
    public int Orden { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Codigo { get; private set; } = string.Empty;
    public string Descripcion { get; private set; } = string.Empty;
    public decimal Cantidad { get; private set; }
    public decimal CostoUnitario { get; private set; }
    public TasaItbis TasaItbis { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total => Subtotal + Itbis;

    /// <summary>Vencimiento de este producto en esta recepción (opcional). Alimenta el reporte de próximos a vencer.</summary>
    public DateOnly? FechaVencimiento { get; private set; }

    /// <summary>ISR retenido de la línea (se redondea por línea, igual que en el E41).</summary>
    public decimal IsrRetenido(decimal porcentaje) => Montos.Redondear(Subtotal * porcentaje / 100m);
}

public enum OrigenCuentaPorPagar
{
    Compra = 1,
    Gasto = 2,

    /// <summary>Nota de débito del suplidor.</summary>
    NotaDebito = 3,
}

public enum EstadoCuentaPorPagar
{
    Pendiente = 1,
    Pagada = 2,
}

/// <summary>Factura de un suplidor pendiente de pago (flujo 3.19).</summary>
public sealed class CuentaPorPagar : EntidadAuditable
{
    private CuentaPorPagar() { }

    public CuentaPorPagar(Guid suplidorId, OrigenCuentaPorPagar origen, Guid origenId, string documento, DateTimeOffset fecha, DateOnly vencimiento, decimal monto)
    {
        if (monto <= 0)
        {
            throw new DominioException("El monto de la cuenta por pagar debe ser mayor que cero.");
        }

        SuplidorId = Guardia.Id(suplidorId, "El suplidor");
        Origen = origen;
        OrigenId = origenId;
        Documento = Guardia.Texto(documento, "El documento", 30);
        Fecha = fecha;
        Vencimiento = vencimiento;
        Monto = monto;
        Saldo = monto;
        Estado = EstadoCuentaPorPagar.Pendiente;
    }

    public Guid SuplidorId { get; private set; }
    public OrigenCuentaPorPagar Origen { get; private set; }
    public Guid OrigenId { get; private set; }

    /// <summary>NCF del suplidor o número interno.</summary>
    public string Documento { get; private set; } = string.Empty;

    public DateTimeOffset Fecha { get; private set; }
    public DateOnly Vencimiento { get; private set; }
    public decimal Monto { get; private set; }
    public decimal Saldo { get; private set; }
    public EstadoCuentaPorPagar Estado { get; private set; }

    public int DiasParaVencer(DateOnly hoy) => Vencimiento.DayNumber - hoy.DayNumber;

    public decimal Aplicar(decimal monto)
    {
        if (monto <= 0 || Estado == EstadoCuentaPorPagar.Pagada)
        {
            return 0;
        }

        var aplicado = Math.Min(monto, Saldo);
        Saldo -= aplicado;
        if (Saldo == 0)
        {
            Estado = EstadoCuentaPorPagar.Pagada;
        }

        return aplicado;
    }
}

public enum MetodoPagoSuplidor
{
    Efectivo = 1,
    Transferencia = 2,
    Cheque = 3,
    Tarjeta = 4,
}

/// <summary>Pago a un suplidor aplicado a una o varias facturas (de la más antigua a la más nueva).</summary>
public sealed class PagoSuplidor : EntidadAuditable
{
    private readonly List<AplicacionPagoSuplidor> _aplicaciones = [];

    private PagoSuplidor() { }

    public PagoSuplidor(long numero, Guid suplidorId, DateTimeOffset fecha, decimal monto, MetodoPagoSuplidor metodo, string? referencia, string usuario)
    {
        if (monto <= 0)
        {
            throw new DominioException("El pago debe ser mayor que cero.");
        }

        if (metodo != MetodoPagoSuplidor.Efectivo && string.IsNullOrWhiteSpace(referencia))
        {
            throw new DominioException("Indique la referencia del pago (número de transferencia, cheque o aprobación).");
        }

        Numero = numero;
        SuplidorId = Guardia.Id(suplidorId, "El suplidor");
        Fecha = fecha;
        Monto = monto;
        Metodo = metodo;
        Referencia = Guardia.TextoOpcional(referencia, "La referencia", 60);
        Usuario = Guardia.Texto(usuario, "El usuario", 100);
    }

    public long Numero { get; private set; }
    public Guid SuplidorId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public decimal Monto { get; private set; }
    public MetodoPagoSuplidor Metodo { get; private set; }
    public string? Referencia { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public IReadOnlyCollection<AplicacionPagoSuplidor> Aplicaciones => _aplicaciones;

    public string NumeroTexto => $"PS-{Numero:D6}";

    /// <summary>Aplica el pago a las cuentas pendientes en el orden dado. No puede quedar sin aplicar.</summary>
    public void Aplicar(IEnumerable<CuentaPorPagar> cuentas)
    {
        var restante = Monto;
        foreach (var cuenta in cuentas)
        {
            if (restante <= 0)
            {
                break;
            }

            var aplicado = cuenta.Aplicar(restante);
            if (aplicado > 0)
            {
                _aplicaciones.Add(new AplicacionPagoSuplidor(Id, cuenta.Id, aplicado));
                restante -= aplicado;
            }
        }

        if (restante > 0)
        {
            throw new DominioException($"El pago supera lo que se le debe al suplidor en RD$ {restante:N2}.");
        }
    }
}

public sealed class AplicacionPagoSuplidor : BaseEntity, INoAuditable
{
    private AplicacionPagoSuplidor() { }

    internal AplicacionPagoSuplidor(Guid pagoId, Guid cuentaId, decimal monto)
    {
        PagoId = pagoId;
        CuentaId = cuentaId;
        Monto = monto;
    }

    public Guid PagoId { get; private set; }
    public Guid CuentaId { get; private set; }
    public decimal Monto { get; private set; }
}

/// <summary>Categoría de gasto (luz, alquiler, agua, transporte, compras menores…).</summary>
public sealed class CategoriaGasto : EntidadAuditable
{
    private CategoriaGasto() { }

    public CategoriaGasto(string nombre, int tipoBienServicio)
    {
        Actualizar(nombre, tipoBienServicio, true);
    }

    public string Nombre { get; private set; } = string.Empty;

    /// <summary>Tipo 606 que se propone al registrar el gasto.</summary>
    public int TipoBienServicio { get; private set; }

    public bool Activa { get; private set; }

    public void Actualizar(string nombre, int tipoBienServicio, bool activa)
    {
        Nombre = Guardia.Texto(nombre, "El nombre de la categoría", 60);
        TipoBienServicio = TiposBienServicio.Validar(tipoBienServicio);
        Activa = activa;
    }

    public static IReadOnlyList<CategoriaGasto> CrearIniciales() =>
    [
        new("Energía eléctrica", 2), new("Agua", 2), new("Teléfono e internet", 2), new("Alquiler", 3), new("Transporte y combustible", 2),
        new("Compras menores", 2), new("Mantenimiento y reparaciones", 2), new("Nómina y personal", 1), new("Gastos bancarios", 7), new("Otros", 6),
    ];
}

public enum MetodoPagoGasto
{
    /// <summary>Efectivo de la caja (registrado como salida en una caja).</summary>
    EfectivoCaja = 1,

    Efectivo = 2,
    Transferencia = 3,
    Cheque = 4,
    Tarjeta = 5,

    /// <summary>A crédito con un suplidor: genera una cuenta por pagar.</summary>
    Credito = 6,
}

/// <summary>
/// Gasto (flujo 3.20). Puede venir de una salida de efectivo de una caja (queda "por clasificar" hasta que
/// el administrador le pone categoría y comprobante) o registrarse en el panel. Un gasto menor sin
/// comprobante del proveedor se respalda con un E43 emitido por la empresa.
/// </summary>
public sealed class Gasto : EntidadAuditable
{
    private Gasto() { }

    public static Gasto Registrar(
        long numero, DateTimeOffset fecha, CategoriaGasto categoria, string descripcion, string? proveedorNombre, string? proveedorDocumento,
        ComprobanteCompra comprobante, string? ncf, decimal subtotal, decimal itbis, MetodoPagoGasto metodo, Suplidor? suplidor, DateOnly? vencimiento,
        string usuario)
    {
        var gasto = new Gasto { Numero = numero, Fecha = fecha, Usuario = Guardia.Texto(usuario, "El usuario", 100), Metodo = metodo };
        gasto.Clasificar(categoria, descripcion, proveedorNombre, proveedorDocumento, comprobante, ncf, subtotal, itbis);
        if (metodo == MetodoPagoGasto.Credito)
        {
            gasto.SuplidorId = suplidor?.Id ?? throw new DominioException("Un gasto a crédito necesita el suplidor al que se le debe.");
            if (!suplidor.EsDeGastos)
            {
                throw new DominioException($"{suplidor.Nombre} es un suplidor de mercancía. Márquelo como de gastos o de ambos en Suplidores.");
            }

            gasto.Vencimiento = vencimiento ?? HoraDominicana.Fecha(fecha).AddDays(suplidor.DiasCredito);
        }

        return gasto;
    }

    /// <summary>Salida de efectivo de una caja que se registra como gasto pendiente de clasificar.</summary>
    public static Gasto DeSalidaDeCaja(long numero, Guid movimientoCajaId, Guid terminalId, DateTimeOffset fecha, string motivo, decimal monto, string usuario) =>
        new()
        {
            Numero = numero,
            MovimientoCajaId = movimientoCajaId,
            TerminalId = terminalId,
            Fecha = fecha,
            Descripcion = Guardia.Texto(motivo, "La descripción", 300),
            Subtotal = monto,
            Total = monto,
            Metodo = MetodoPagoGasto.EfectivoCaja,
            Comprobante = ComprobanteCompra.Ninguno,
            Usuario = Guardia.Texto(usuario, "El usuario", 100),
            PorClasificar = true,
        };

    public long Numero { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public Guid? CategoriaId { get; private set; }
    public int TipoBienServicio { get; private set; }
    public string Descripcion { get; private set; } = string.Empty;
    public string? ProveedorNombre { get; private set; }
    public string? ProveedorDocumento { get; private set; }
    public ComprobanteCompra Comprobante { get; private set; }
    public string? Ncf { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total { get; private set; }
    public MetodoPagoGasto Metodo { get; private set; }
    public Guid? SuplidorId { get; private set; }
    public DateOnly? Vencimiento { get; private set; }
    public Guid? TerminalId { get; private set; }
    public Guid? MovimientoCajaId { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public bool PorClasificar { get; private set; }

    /// <summary>e-NCF del comprobante de gastos menores (E43) que emitió la empresa.</summary>
    public string? ENcf { get; private set; }

    public string NumeroTexto => $"G-{Numero:D6}";

    /// <summary>Categoría, proveedor y comprobante. En un gasto de caja el total no cambia (es el efectivo que salió).</summary>
    public void Clasificar(
        CategoriaGasto categoria, string descripcion, string? proveedorNombre, string? proveedorDocumento, ComprobanteCompra comprobante, string? ncf,
        decimal subtotal, decimal itbis)
    {
        if (ENcf is not null)
        {
            throw new DominioException("El gasto ya tiene su E43 emitido: no se puede reclasificar.");
        }

        if (comprobante == ComprobanteCompra.CompraE41)
        {
            throw new DominioException("El E41 es para compras a suplidores informales, no para gastos.");
        }

        var normalizado = FormatoNcf.Normalizar(ncf);
        if (comprobante == ComprobanteCompra.DelSuplidor && normalizado is null)
        {
            throw new DominioException("Indique el NCF o e-NCF del proveedor.");
        }

        if (subtotal < 0 || itbis < 0)
        {
            throw new DominioException("Los montos no pueden ser negativos.");
        }

        if (comprobante == ComprobanteCompra.GastoMenorE43 && itbis > 0)
        {
            throw new DominioException("Un gasto menor (E43) no lleva ITBIS.");
        }

        if (MovimientoCajaId is not null && subtotal + itbis != Total)
        {
            throw new DominioException($"El gasto salió de la caja por RD$ {Total:N2}: subtotal + ITBIS debe dar ese monto.");
        }

        if (subtotal + itbis <= 0)
        {
            throw new DominioException("El gasto debe ser mayor que cero.");
        }

        CategoriaId = categoria.Id;
        TipoBienServicio = categoria.TipoBienServicio;
        Descripcion = Guardia.Texto(descripcion, "La descripción", 300);
        ProveedorNombre = Guardia.TextoOpcional(proveedorNombre, "El proveedor", 150);
        ProveedorDocumento = Venta.NormalizarDocumento(proveedorDocumento);
        Comprobante = comprobante;
        Ncf = comprobante == ComprobanteCompra.DelSuplidor ? normalizado : null;
        Subtotal = subtotal;
        Itbis = itbis;
        Total = subtotal + itbis;
        PorClasificar = false;
    }

    public void AsignarENcf(string encf)
    {
        if (!NumeroENcf.TryLeer(encf, out var tipo, out _) || tipo != TipoComprobanteFiscal.GastosMenores)
        {
            throw new DominioException("El e-NCF no es de gastos menores (E43).");
        }

        ENcf = encf;
    }
}
