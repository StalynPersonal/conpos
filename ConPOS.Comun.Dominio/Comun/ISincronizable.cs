namespace ConPOS.Comun.Dominio.Comun;

/// <summary>
/// Entidad que las cajas descargan de forma incremental (pull).
/// <see cref="ChangeVersion"/> lo asigna el servidor desde un contador global;
/// los borrados son lógicos para que las cajas también se enteren.
/// </summary>
public interface ISincronizable
{
    long ChangeVersion { get; }
    bool Eliminado { get; }
}
