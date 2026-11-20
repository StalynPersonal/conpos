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

    public void Actualizar(string nombre) => Nombre = Guardia.Texto(nombre, "El nombre de la categoría", 100);

    public void CambiarEstado(bool activa) => Activa = activa;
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
}
