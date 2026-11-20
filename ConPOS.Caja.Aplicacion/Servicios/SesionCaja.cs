using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Aplicacion.Servicios;

public sealed class SesionCaja : ISesionCaja
{
    public SesionUsuario? Actual { get; private set; }

    public bool HaySesion => Actual is not null;

    public event Action? Cambio;

    public void Iniciar(SesionUsuario sesion)
    {
        Actual = sesion;
        Cambio?.Invoke();
    }

    public void Cerrar()
    {
        Actual = null;
        Cambio?.Invoke();
    }

    public bool TienePermiso(string permiso) => Actual?.Permisos.Contains(permiso) == true;
}
