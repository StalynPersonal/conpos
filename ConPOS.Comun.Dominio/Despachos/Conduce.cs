using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Despachos;

public enum DestinoConduce
{
    /// <summary>El cliente retira en el almacén.</summary>
    Almacen = 1,
    Domicilio = 2,
    Obra = 3,
}

/// <summary>Pendiente → Despachado → Cerrado. Despachado puede volver a Pendiente (no se entregó); Cerrado es definitivo.</summary>
public enum EstadoConduce
{
    Pendiente = 1,

    /// <summary>Salió para envío o está preparado para retirar; se imprime el comprobante para que el cliente firme.</summary>
    Despachado = 2,

    Cerrado = 3,
}

/// <summary>Qué pasó en cada punto de la línea de tiempo del conduce.</summary>
public enum TipoMovimientoConduce
{
    Creado = 1,
    Despachado = 2,

    /// <summary>Se despachó pero no se entregó (cliente ausente, dirección errónea…): vuelve a pendiente con un motivo.</summary>
    VueltaAPendiente = 3,

    /// <summary>Entrega registrada al cerrar: deja el conduce Cerrado, o Pendiente si fue parcial.</summary>
    Entrega = 4,
}

public sealed record DatosLineaConduce(Guid LineaVentaId, decimal Cantidad);

/// <summary>
/// Conduce de despacho (flujo 3.15): mercancía vendida que el cliente no se llevó. El inventario ya salió
/// al facturar; el conduce controla lo que falta entregar. Se crea en la caja al cobrar y el almacén
/// registra las entregas en el servidor (total o parcial).
/// </summary>
public sealed class Conduce : BaseEntity, INoAuditable
{
    private readonly List<LineaConduce> _lineas = [];
    private readonly List<EntregaConduce> _entregas = [];
    private readonly List<MovimientoConduce> _movimientos = [];

    private Conduce() { }

    private Conduce(Guid id) : base(id) { }

    public Guid TerminalId { get; private set; }

    /// <summary>Consecutivo propio del conduce en su caja (0 en los conduces anteriores a la numeración propia).</summary>
    public long Numero { get; private set; }

    /// <summary>Código de sucursal + caja (p. ej. 0101), el de la venta.</summary>
    public string? CodigoCaja { get; private set; }

    public Guid VentaId { get; private set; }
    public string NumeroVenta { get; private set; } = string.Empty;
    public DateTimeOffset Fecha { get; private set; }
    public string ClienteNombre { get; private set; } = string.Empty;
    public DestinoConduce Destino { get; private set; }
    public string? Direccion { get; private set; }
    public string? Contacto { get; private set; }
    public string? Telefono { get; private set; }
    public EstadoConduce Estado { get; private set; }

    public IReadOnlyCollection<LineaConduce> Lineas => _lineas;
    public IReadOnlyCollection<EntregaConduce> Entregas => _entregas;

    /// <summary>Línea de tiempo: cada cambio de estado con fecha, usuario y detalle.</summary>
    public IReadOnlyCollection<MovimientoConduce> Movimientos => _movimientos;

    /// <summary>Veces que se despachó y volvió a pendiente sin entregarse.</summary>
    public int IntentosFallidos => _movimientos.Count(m => m.Tipo == TipoMovimientoConduce.VueltaAPendiente);

    /// <summary>CD-0101-000001: su propio consecutivo por caja, como DEV y COT. Los antiguos, sin número, llevan el de la venta.</summary>
    public string NumeroTexto => Numero <= 0 ? $"CD-{NumeroVenta}"
        : CodigoCaja is { Length: > 0 } prefijo ? $"CD-{prefijo}-{Numero:D6}" : $"CD-{Numero:D6}";

    public static Conduce Crear(
        Guid id, long numero, Venta venta, DestinoConduce destino, string? direccion, string? contacto, string? telefono, IReadOnlyCollection<DatosLineaConduce> lineas)
    {
        if (!Enum.IsDefined(destino))
        {
            throw new DominioException("Destino del conduce no reconocido.");
        }

        if (destino != DestinoConduce.Almacen && string.IsNullOrWhiteSpace(direccion))
        {
            throw new DominioException("Indique la dirección de entrega.");
        }

        var conduce = new Conduce(id)
        {
            TerminalId = venta.TerminalId,
            Numero = numero > 0 ? numero : throw new DominioException("El número del conduce no es válido."),
            CodigoCaja = venta.CodigoCaja,
            VentaId = venta.Id,
            NumeroVenta = venta.NumeroTexto,
            Fecha = venta.Fecha,
            ClienteNombre = venta.ClienteNombre,
            Destino = destino,
            Direccion = Guardia.TextoOpcional(direccion, "La dirección", 200),
            Contacto = Guardia.TextoOpcional(contacto, "El contacto", 100),
            Telefono = Guardia.TextoOpcional(telefono, "El teléfono", 30),
            Estado = EstadoConduce.Pendiente,
        };

        foreach (var datos in lineas.Where(l => l.Cantidad > 0).GroupBy(l => l.LineaVentaId))
        {
            var linea = venta.Lineas.FirstOrDefault(l => l.Id == datos.Key) ?? throw new DominioException("Un artículo del conduce no pertenece a la venta.");
            if (linea.EsServicio)
            {
                continue;   // Un servicio no se despacha: no hay mercancía que entregar.
            }

            var cantidad = datos.Sum(d => d.Cantidad);
            if (cantidad > linea.Cantidad)
            {
                throw new DominioException($"No se puede despachar más de lo vendido de \"{linea.Descripcion}\".");
            }

            conduce._lineas.Add(new LineaConduce(conduce.Id, linea, cantidad));
        }

        if (conduce._lineas.Count == 0)
        {
            throw new DominioException("El conduce no tiene artículos pendientes de entregar.");
        }

        conduce.Anotar(venta.Fecha, TipoMovimientoConduce.Creado, string.IsNullOrWhiteSpace(venta.Usuario) ? "caja" : venta.Usuario, null);
        return conduce;
    }

    /// <summary>True si lo despachado completa todo lo que faltaba (entonces el cierre puede dejarlo Cerrado).</summary>
    public bool DespachoCompleto => Estado == EstadoConduce.Despachado && _lineas.All(l => l.EnCamino == l.Pendiente);

    /// <summary>
    /// Sale para envío (o queda preparado para retirar) con las cantidades indicadas por artículo, que no pasan de lo
    /// pendiente. Solo desde Pendiente. El comprobante para firmar lleva exactamente lo despachado.
    /// </summary>
    public void Despachar(DateTimeOffset fecha, string usuario, IReadOnlyDictionary<Guid, decimal> cantidades)
    {
        if (Estado != EstadoConduce.Pendiente)
        {
            throw new DominioException(Estado == EstadoConduce.Cerrado ? "El conduce ya está cerrado." : "El conduce ya está despachado.");
        }

        var despachadas = cantidades.Where(c => c.Value > 0).ToList();
        if (despachadas.Count == 0)
        {
            throw new DominioException("Indique las cantidades que se despachan.");
        }

        var detalle = new List<string>();
        foreach (var (lineaId, cantidad) in despachadas)
        {
            var linea = _lineas.FirstOrDefault(l => l.Id == lineaId) ?? throw new DominioException("El artículo no pertenece al conduce.");
            linea.Despachar(cantidad);
            detalle.Add($"{cantidad:0.####} {linea.Unidad} {linea.Descripcion}");
        }

        Estado = EstadoConduce.Despachado;
        Anotar(fecha, TipoMovimientoConduce.Despachado, usuario, $"Despachó {string.Join("; ", detalle)}");
    }

    /// <summary>Se despachó pero no se entregó: vuelve a Pendiente con el motivo (queda en la línea de tiempo).</summary>
    public void VolverAPendiente(DateTimeOffset fecha, string usuario, string motivo)
    {
        if (Estado != EstadoConduce.Despachado)
        {
            throw new DominioException(Estado == EstadoConduce.Cerrado ? "El conduce ya está cerrado: no se puede cambiar." : "El conduce ya está pendiente.");
        }

        var texto = Guardia.Texto(motivo, "El motivo", 300);
        foreach (var linea in _lineas)
        {
            linea.QuitarDelCamino();
        }

        Estado = EstadoConduce.Pendiente;
        Anotar(fecha, TipoMovimientoConduce.VueltaAPendiente, usuario, texto);
    }

    /// <summary>
    /// Cierre con la entrega (quién recibió y su cédula). Solo un conduce despachado se cierra. Si se entregó todo
    /// queda Cerrado (definitivo); si fue parcial, vuelve a Pendiente con el resto para el próximo viaje.
    /// </summary>
    public EntregaConduce RegistrarEntrega(DateTimeOffset fecha, string recibidoPor, string? cedula, string usuario, IReadOnlyDictionary<Guid, decimal> cantidades)
    {
        if (Estado == EstadoConduce.Cerrado)
        {
            throw new DominioException("El conduce ya se entregó completo.");
        }

        if (Estado != EstadoConduce.Despachado)
        {
            throw new DominioException("Despache el conduce antes de cerrarlo.");
        }

        if (string.IsNullOrWhiteSpace(cedula))
        {
            throw new DominioException("Indique la cédula de quien recibe.");
        }

        var entregadas = cantidades.Where(c => c.Value > 0).ToList();
        if (entregadas.Count == 0)
        {
            throw new DominioException("Indique las cantidades entregadas.");
        }

        var detalle = new List<string>();
        foreach (var (lineaId, cantidad) in entregadas)
        {
            var linea = _lineas.FirstOrDefault(l => l.Id == lineaId) ?? throw new DominioException("El artículo no pertenece al conduce.");
            linea.Entregar(cantidad);
            detalle.Add($"{cantidad:0.####} {linea.Unidad} {linea.Descripcion}");
        }

        var secuencia = _entregas.Count + 1;
        var entrega = new EntregaConduce(
            Id, secuencia, fecha,
            Guardia.Texto(recibidoPor, "Quién recibe", 100),
            Guardia.TextoOpcional(cedula, "La cédula", 20),
            Guardia.Texto(usuario, "El usuario", 100),
            string.Join("; ", detalle));
        _entregas.Add(entrega);
        foreach (var linea in _lineas)
        {
            linea.QuitarDelCamino();   // lo despachado que no se recibió vuelve a quedar pendiente
        }

        Estado = _lineas.All(l => l.Pendiente == 0) ? EstadoConduce.Cerrado : EstadoConduce.Pendiente;
        Anotar(fecha, TipoMovimientoConduce.Entrega, entrega.Usuario,
            $"Entregó {entrega.Detalle} · Recibió: {entrega.RecibidoPor} · Céd. {entrega.Cedula}", entrega.Secuencia);
        return entrega;
    }

    private void Anotar(DateTimeOffset fecha, TipoMovimientoConduce tipo, string usuario, string? detalle, int? secuenciaEntrega = null) =>
        _movimientos.Add(new MovimientoConduce(Id, fecha, tipo, Estado, Guardia.Texto(usuario, "El usuario", 100), detalle, secuenciaEntrega));
}

/// <summary>Un punto de la línea de tiempo del conduce: qué pasó, en qué estado quedó, quién y cuándo.</summary>
public sealed class MovimientoConduce : BaseEntity, INoAuditable
{
    private MovimientoConduce() { }

    internal MovimientoConduce(Guid conduceId, DateTimeOffset fecha, TipoMovimientoConduce tipo, EstadoConduce estado, string usuario, string? detalle, int? secuenciaEntrega)
    {
        ConduceId = conduceId;
        Fecha = fecha;
        Tipo = tipo;
        Estado = estado;
        Usuario = usuario;
        Detalle = detalle is { Length: > 1000 } ? detalle[..1000] : detalle;
        SecuenciaEntrega = secuenciaEntrega;
    }

    public Guid ConduceId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public TipoMovimientoConduce Tipo { get; private set; }

    /// <summary>Estado en que quedó el conduce después de este movimiento.</summary>
    public EstadoConduce Estado { get; private set; }

    public string Usuario { get; private set; } = string.Empty;
    public string? Detalle { get; private set; }

    /// <summary>Entrega a la que corresponde (para reimprimir su comprobante firmado).</summary>
    public int? SecuenciaEntrega { get; private set; }
}

public sealed class LineaConduce : BaseEntity, INoAuditable
{
    private LineaConduce() { }

    internal LineaConduce(Guid conduceId, LineaVenta linea, decimal cantidad)
    {
        ConduceId = conduceId;
        LineaVentaId = linea.Id;
        ProductoId = linea.ProductoId;
        Codigo = linea.Codigo;
        Descripcion = linea.Descripcion;
        Unidad = linea.Unidad;
        Cantidad = cantidad;
    }

    public Guid ConduceId { get; private set; }
    public Guid LineaVentaId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string Codigo { get; private set; } = string.Empty;
    public string Descripcion { get; private set; } = string.Empty;
    public string Unidad { get; private set; } = string.Empty;
    public decimal Cantidad { get; private set; }
    public decimal Entregada { get; private set; }

    /// <summary>Lo despachado en el viaje actual, aún sin entregar (0 si el conduce no está despachado).</summary>
    public decimal EnCamino { get; private set; }

    public decimal Pendiente => Cantidad - Entregada;

    internal void Despachar(decimal cantidad)
    {
        if (cantidad > Pendiente)
        {
            throw new DominioException($"De \"{Descripcion}\" quedan {Pendiente:0.####} por entregar.");
        }

        EnCamino = cantidad;
    }

    internal void QuitarDelCamino() => EnCamino = 0;

    internal void Entregar(decimal cantidad)
    {
        if (cantidad > EnCamino)
        {
            throw new DominioException($"De \"{Descripcion}\" se despacharon {EnCamino:0.####}: no se puede recibir más.");
        }

        Entregada += cantidad;
    }
}

public sealed class EntregaConduce : BaseEntity, INoAuditable
{
    private EntregaConduce() { }

    internal EntregaConduce(Guid conduceId, int secuencia, DateTimeOffset fecha, string recibidoPor, string? cedula, string usuario, string detalle)
    {
        ConduceId = conduceId;
        Secuencia = secuencia;
        Fecha = fecha;
        RecibidoPor = recibidoPor;
        Cedula = cedula;
        Usuario = usuario;
        Detalle = detalle.Length > 1000 ? detalle[..1000] : detalle;
    }

    public Guid ConduceId { get; private set; }

    /// <summary>Número de entrega correlativo dentro del conduce (1, 2, 3…), para el comprobante firmado.</summary>
    public int Secuencia { get; private set; }

    public DateTimeOffset Fecha { get; private set; }
    public string RecibidoPor { get; private set; } = string.Empty;
    public string? Cedula { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public string Detalle { get; private set; } = string.Empty;
}
