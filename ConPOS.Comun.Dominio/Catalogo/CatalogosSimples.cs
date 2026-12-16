using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Catalogo;

/// <summary>Unidad de medida (UND, M, LB, PIE, CAJA...). Si no permite decimales, solo se vende en enteros.</summary>
public sealed class Unidad : EntidadSincronizable
{
    private Unidad() { }

    public Unidad(string codigo, string nombre, bool permiteDecimales)
    {
        Actualizar(codigo, nombre, permiteDecimales);
        Activa = true;
    }

    public string Codigo { get; private set; } = string.Empty;
    public string Nombre { get; private set; } = string.Empty;
    public bool PermiteDecimales { get; private set; }
    public bool Activa { get; private set; }

    public void Actualizar(string codigo, string nombre, bool permiteDecimales)
    {
        var limpio = Guardia.Texto(codigo, "El código de la unidad", 10).ToUpperInvariant();
        Codigo = limpio.All(char.IsAsciiLetterOrDigit)
            ? limpio
            : throw new DominioException("El código de la unidad solo puede tener letras y números.");
        Nombre = Guardia.Texto(nombre, "El nombre de la unidad", 50);
        PermiteDecimales = permiteDecimales;
    }

    public void CambiarEstado(bool activa) => Activa = activa;

    private Unidad(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static Unidad Replicar(Guid id, string codigo, string nombre, bool permiteDecimales, bool activa, long version, bool eliminado)
    {
        var unidad = new Unidad(id) { Codigo = codigo, Nombre = nombre, PermiteDecimales = permiteDecimales, Activa = activa };
        unidad.EstablecerVersionReplicada(version, eliminado);
        return unidad;
    }

    public static IReadOnlyList<Unidad> CrearUnidadesIniciales() =>
    [
        new("UND", "Unidad", false),
        new("M", "Metro", true),
        new("PIE", "Pie", true),
        new("LB", "Libra", true),
        new("KG", "Kilogramo", true),
        new("GAL", "Galón", true),
        new("FUNDA", "Funda", false),
        new("CAJA", "Caja", false),
        new("ROLLO", "Rollo", false),
        new("PAQ", "Paquete", false),
        new("PAR", "Par", false),
        new("JUEGO", "Juego", false),
    ];
}

public sealed class Categoria : EntidadSincronizable
{
    public const string General = "General";

    private Categoria() { }

    public Categoria(string nombre)
    {
        Actualizar(nombre);
        Activa = true;
    }

    public string Nombre { get; private set; } = string.Empty;
    public bool Activa { get; private set; }

    /// <summary>Si sus productos dan puntos de fidelidad (falso = ninguno de la categoría acumula).</summary>
    public bool AcumulaPuntos { get; private set; } = true;

    public void Actualizar(string nombre) => Nombre = Guardia.Texto(nombre, "El nombre de la categoría", 100);

    public void CambiarAcumulaPuntos(bool acumula) => AcumulaPuntos = acumula;

    public void CambiarEstado(bool activa) => Activa = activa;

    private Categoria(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static Categoria Replicar(Guid id, string nombre, bool activa, long version, bool eliminado)
    {
        var categoria = new Categoria(id) { Nombre = nombre, Activa = activa };
        categoria.EstablecerVersionReplicada(version, eliminado);
        return categoria;
    }
}

/// <summary>Motivo de una devolución (catálogo del panel, replicado a las cajas). El cajero elige uno de la lista.</summary>
public sealed class MotivoDevolucion : EntidadSincronizable
{
    private MotivoDevolucion() { }

    public MotivoDevolucion(string nombre)
    {
        Actualizar(nombre);
        Activo = true;
    }

    public string Nombre { get; private set; } = string.Empty;
    public bool Activo { get; private set; }

    public void Actualizar(string nombre) => Nombre = Guardia.Texto(nombre, "El motivo de devolución", 100);

    public void CambiarEstado(bool activo) => Activo = activo;

    private MotivoDevolucion(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static MotivoDevolucion Replicar(Guid id, string nombre, bool activo, long version, bool eliminado)
    {
        var motivo = new MotivoDevolucion(id) { Nombre = nombre, Activo = activo };
        motivo.EstablecerVersionReplicada(version, eliminado);
        return motivo;
    }

    public static IReadOnlyList<MotivoDevolucion> CrearIniciales() =>
    [
        new("Producto defectuoso"),
        new("Producto equivocado"),
        new("Mercancía en mal estado"),
        new("El cliente desistió"),
        new("Error en la factura"),
    ];
}

public sealed class Marca : EntidadSincronizable
{
    private Marca() { }

    public Marca(string nombre)
    {
        Actualizar(nombre);
        Activa = true;
    }

    public string Nombre { get; private set; } = string.Empty;
    public bool Activa { get; private set; }

    public void Actualizar(string nombre) => Nombre = Guardia.Texto(nombre, "El nombre de la marca", 100);

    public void CambiarEstado(bool activa) => Activa = activa;

    private Marca(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static Marca Replicar(Guid id, string nombre, bool activa, long version, bool eliminado)
    {
        var marca = new Marca(id) { Nombre = nombre, Activa = activa };
        marca.EstablecerVersionReplicada(version, eliminado);
        return marca;
    }
}

/// <summary>
/// Lista de precios. La predeterminada ("Detalle") aplica a todos los clientes; otra lista
/// (ej. "Contratistas") se asigna a clientes concretos y tiene prioridad cuando tiene precio.
/// </summary>
public sealed class ListaPrecio : EntidadSincronizable
{
    public const string Detalle = "Detalle";
    public const string Mayorista = "Mayorista";

    private ListaPrecio() { }

    public ListaPrecio(string nombre, bool esPredeterminada)
    {
        Actualizar(nombre);
        EsPredeterminada = esPredeterminada;
        Activa = true;
    }

    public string Nombre { get; private set; } = string.Empty;
    public bool EsPredeterminada { get; private set; }
    public bool Activa { get; private set; }

    public void Actualizar(string nombre) => Nombre = Guardia.Texto(nombre, "El nombre de la lista", 80);

    public void CambiarEstado(bool activa)
    {
        if (!activa && EsPredeterminada)
        {
            throw new DominioException("La lista predeterminada no se puede desactivar.");
        }

        Activa = activa;
    }

    private ListaPrecio(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static ListaPrecio Replicar(Guid id, string nombre, bool esPredeterminada, bool activa, long version, bool eliminado)
    {
        var lista = new ListaPrecio(id) { Nombre = nombre, EsPredeterminada = esPredeterminada, Activa = activa };
        lista.EstablecerVersionReplicada(version, eliminado);
        return lista;
    }
}
