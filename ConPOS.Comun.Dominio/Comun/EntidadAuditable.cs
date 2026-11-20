namespace ConPOS.Comun.Dominio.Comun;

/// <summary>Entidad con auditoría. Los campos los completa la infraestructura al guardar.</summary>
public abstract class EntidadAuditable : BaseEntity, IAuditable
{
    protected EntidadAuditable() { }

    protected EntidadAuditable(Guid id) : base(id) { }

    public DateTimeOffset CreadoEn { get; private set; }
    public string? CreadoPor { get; private set; }
    public DateTimeOffset? ModificadoEn { get; private set; }
    public string? ModificadoPor { get; private set; }
}
