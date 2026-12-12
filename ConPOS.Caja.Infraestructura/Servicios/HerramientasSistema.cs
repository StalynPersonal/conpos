using System.Diagnostics;
using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Infraestructura.Servicios;

/// <summary>Abre utilidades de Windows desde el POS (la calculadora).</summary>
internal sealed class HerramientasSistema : IHerramientasSistema
{
    public void AbrirCalculadora() => Process.Start(new ProcessStartInfo("calc.exe") { UseShellExecute = true })?.Dispose();
}
