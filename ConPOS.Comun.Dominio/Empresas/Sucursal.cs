using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Empresas;

public sealed class Sucursal : EntidadSincronizable
{
    private Sucursal() { }

    public Sucursal(string codigo, string nombre, string? direccion)
    {
        Actualizar(codigo, nombre, direccion);
        Activa = true;
    }

    /// <summary>Código de la sucursal (2 dígitos), que encabeza el número de factura: 01 → 0101-000001.</summary>
    public string Codigo { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;
    public string? Direccion { get; private set; }
    public bool Activa { get; private set; }

    public void Actualizar(string codigo, string nombre, string? direccion)
    {
        Codigo = NormalizarCodigo(codigo);
        Nombre = Guardia.Texto(nombre, "El nombre de la sucursal", 150);
        Direccion = Guardia.TextoOpcional(direccion, "La dirección", 300);
    }

    /// <summary>Deja el código en 2 dígitos (ej. "1" → "01"); entre 01 y 99.</summary>
    public static string NormalizarCodigo(string? codigo)
    {
        var digitos = new string((codigo ?? string.Empty).Where(char.IsDigit).ToArray());
        return digitos.Length is >= 1 and <= 2 && int.Parse(digitos) >= 1
            ? int.Parse(digitos).ToString("D2")
            : throw new DominioException("El código de la sucursal debe ser un número de 1 o 2 dígitos (01 a 99).");
    }

    public void Desactivar() => Activa = false;
    public void Activar() => Activa = true;
}
