using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Empresas;

/// <summary>Empresa dueña de la instalación (una por servidor).</summary>
public sealed class Empresa : EntidadAuditable
{
    private Empresa() { }

    public Empresa(string nombre, string rnc, string? nombreComercial, string? direccion, string? telefono)
    {
        Actualizar(nombre, rnc, nombreComercial, direccion, telefono);
    }

    public string Nombre { get; private set; } = string.Empty;
    public string Rnc { get; private set; } = string.Empty;
    public string? NombreComercial { get; private set; }
    public string? Direccion { get; private set; }
    public string? Telefono { get; private set; }

    public void Actualizar(string nombre, string rnc, string? nombreComercial, string? direccion, string? telefono)
    {
        Nombre = Guardia.Texto(nombre, "El nombre de la empresa", 200);
        Rnc = NormalizarRnc(rnc);
        NombreComercial = Guardia.TextoOpcional(nombreComercial, "El nombre comercial", 200);
        Direccion = Guardia.TextoOpcional(direccion, "La dirección", 300);
        Telefono = Guardia.TextoOpcional(telefono, "El teléfono", 30);
    }

    /// <summary>RNC (9 dígitos) o cédula (11 dígitos), sin guiones.</summary>
    public static string NormalizarRnc(string? rnc)
    {
        var digitos = new string((rnc ?? string.Empty).Where(char.IsDigit).ToArray());
        return digitos.Length is 9 or 11
            ? digitos
            : throw new DominioException("El RNC debe tener 9 dígitos (o 11 si es cédula).");
    }
}
