using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Empresas;

public sealed class Almacen : EntidadSincronizable
{
    private Almacen() { }

    public Almacen(Guid sucursalId, string nombre, bool esPrincipal)
    {
        SucursalId = Guardia.Id(sucursalId, "La sucursal");
        Nombre = Guardia.Texto(nombre, "El nombre del almacén", 150);
        EsPrincipal = esPrincipal;
    }

    public Guid SucursalId { get; private set; }
    public string Nombre { get; private set; } = string.Empty;
    public bool EsPrincipal { get; private set; }

    public void Renombrar(string nombre) => Nombre = Guardia.Texto(nombre, "El nombre del almacén", 150);
}
