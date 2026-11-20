namespace ConPOS.Caja.Aplicacion.Interfaces;

public interface IInformacionCaja
{
    string VersionLocal { get; }

    /// <summary>Espacio libre en el disco de la base local, en MB (para el latido).</summary>
    long? DiscoLibreMb { get; }
}
