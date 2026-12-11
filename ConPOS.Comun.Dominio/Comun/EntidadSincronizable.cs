namespace ConPOS.Comun.Dominio.Comun;

/// <summary>
/// Entidad maestra que se replica a las cajas. El servidor asigna <see cref="ChangeVersion"/>
/// en cada cambio; nunca se borra físicamente (se marca <see cref="Eliminado"/>).
/// </summary>
public abstract class EntidadSincronizable : EntidadAuditable, ISincronizable
{
    protected EntidadSincronizable() { }

    protected EntidadSincronizable(Guid id) : base(id) { }

    public long ChangeVersion { get; private set; }
    public bool Eliminado { get; private set; }

    public void MarcarEliminado() => Eliminado = true;

    /// <summary>Reactiva una entidad que estaba marcada como eliminada (p. ej. volver a poner una imagen quitada).</summary>
    protected void Restaurar() => Eliminado = false;

    /// <summary>Lo usa la caja al guardar una copia recibida del servidor.</summary>
    protected void EstablecerVersionReplicada(long version, bool eliminado)
    {
        ChangeVersion = version;
        Eliminado = eliminado;
    }
}
