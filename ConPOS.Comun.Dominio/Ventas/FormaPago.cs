using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Ventas;

/// <summary>
/// Forma de pago del catálogo (panel > Catálogos > Formas de pago), replicada a las cajas. El nombre es libre
/// ("Tarjeta Visa/MC", "Transferencia BHD"); el <see cref="Tipo"/> decide cómo se comporta: si da cambio, si pide
/// referencia, su código en el e-CF y su columna en el 607. Se agregan y se editan, nunca se eliminan (se desactivan).
/// Solo tarjeta, transferencia y cheque admiten varias formas; efectivo, crédito y nota de crédito son únicas.
/// El cuadre del turno se hace por forma de pago.
/// </summary>
public sealed class FormaPago : EntidadSincronizable
{
    public const int LargoNombre = 60;

    private FormaPago() { }

    private FormaPago(Guid id) : base(id) { }

    public FormaPago(string nombre, MetodoPago tipo)
    {
        Actualizar(nombre);
        CambiarTipo(tipo);
        Activa = true;
    }

    public string Nombre { get; private set; } = string.Empty;

    /// <summary>Comportamiento de la forma (efectivo, tarjeta, transferencia, cheque, crédito, nota de crédito).</summary>
    public MetodoPago Tipo { get; private set; }

    public bool Activa { get; private set; }

    /// <summary>Una de las seis formas base (una por tipo, con Id fijo).</summary>
    public bool EsBase => Id == IdBase(Tipo);

    public void Actualizar(string nombre) => Nombre = NormalizarNombre(nombre);

    /// <summary>Que no tenga movimientos ni choque con otra forma única lo valida el servicio (necesita los repositorios).</summary>
    public void CambiarTipo(MetodoPago tipo)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new DominioException("Tipo de forma de pago no reconocido.");
        }

        if (EsBaseConId() && tipo != Tipo && Tipo != 0)
        {
            throw new DominioException("El tipo de una forma de pago base no se puede cambiar.");
        }

        Tipo = tipo;
    }

    public void CambiarEstado(bool activa)
    {
        if (!activa && Tipo == MetodoPago.Efectivo)
        {
            throw new DominioException("El efectivo no se puede desactivar: es la forma que da cambio y se cuenta en la gaveta.");
        }

        Activa = activa;
    }

    private bool EsBaseConId() => Enum.GetValues<MetodoPago>().Any(m => Id == IdBase(m));

    /// <summary>Espacios de más fuera; así "Tarjeta  Visa" y "tarjeta visa" se reconocen como el mismo nombre.</summary>
    public static string NormalizarNombre(string nombre) =>
        string.Join(' ', Guardia.Texto(nombre, "El nombre de la forma de pago", LargoNombre).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Tarjeta, transferencia y cheque pueden tener varias formas; las demás, una sola.</summary>
    public static bool PermiteVarias(MetodoPago tipo) => tipo is MetodoPago.Tarjeta or MetodoPago.Transferencia or MetodoPago.Cheque;

    /// <summary>
    /// Id fijo de la forma base de cada tipo. Los pagos, abonos y cuadres de antes del catálogo (sin forma) se
    /// atribuyen a ella, y la caja la conoce aunque todavía no haya sincronizado el catálogo.
    /// </summary>
    public static Guid IdBase(MetodoPago tipo) => new($"00000000-0000-4000-8000-0000000000{(int)tipo:D2}");

    /// <summary>La forma de un pago: la registrada o, en datos anteriores al catálogo, la base de su tipo.</summary>
    public static Guid FormaDe(Guid? formaPagoId, MetodoPago tipo) => formaPagoId ?? IdBase(tipo);

    /// <summary>Nombre de la forma de un pago: el registrado o, en datos anteriores al catálogo, el del tipo.</summary>
    public static string NombreDe(string? nombre, MetodoPago tipo) => string.IsNullOrWhiteSpace(nombre) ? MetodosPago.Nombre(tipo) : nombre;

    /// <summary>Las seis formas base, una por tipo, con su Id fijo.</summary>
    public static IReadOnlyList<FormaPago> CrearIniciales() =>
        Enum.GetValues<MetodoPago>()
            .Select(tipo => new FormaPago(IdBase(tipo)) { Nombre = MetodosPago.Nombre(tipo), Tipo = tipo, Activa = true })
            .ToList();

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static FormaPago Replicar(Guid id, string nombre, MetodoPago tipo, bool activa, long version, bool eliminado)
    {
        var forma = new FormaPago(id) { Nombre = nombre, Tipo = tipo, Activa = activa };
        forma.EstablecerVersionReplicada(version, eliminado);
        return forma;
    }
}
