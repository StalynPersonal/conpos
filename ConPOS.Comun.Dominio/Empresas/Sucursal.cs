using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Empresas;

public sealed class Sucursal : EntidadSincronizable
{
    private Sucursal() { }

    public Sucursal(string nombre, string? direccion)
    {
        Actualizar(nombre, direccion);
        Activa = true;
    }

    public string Nombre { get; private set; } = string.Empty;
    public string? Direccion { get; private set; }
    public bool Activa { get; private set; }

    public void Actualizar(string nombre, string? direccion)
    {
        Nombre = Guardia.Texto(nombre, "El nombre de la sucursal", 150);
        Direccion = Guardia.TextoOpcional(direccion, "La dirección", 300);
    }

    public void Desactivar() => Activa = false;
    public void Activar() => Activa = true;
}
