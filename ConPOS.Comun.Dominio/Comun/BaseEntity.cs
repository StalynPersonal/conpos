namespace ConPOS.Comun.Dominio.Comun;

/// <summary>
/// Base de todas las entidades. El identificador es un UUID v7 (ordenado por tiempo),
/// generado en el origen (caja o servidor) para que sea único globalmente sin coordinación.
/// </summary>
public abstract class BaseEntity
{
    protected BaseEntity()
    {
        Id = Guid.CreateVersion7();
    }

    protected BaseEntity(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("El identificador no puede estar vacío.", nameof(id));
        }

        Id = id;
    }

    public Guid Id { get; private set; }
}
