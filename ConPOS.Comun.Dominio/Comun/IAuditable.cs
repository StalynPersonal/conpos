namespace ConPOS.Comun.Dominio.Comun;

/// <summary>Entidad con datos de auditoría de creación y modificación.</summary>
public interface IAuditable
{
    DateTimeOffset CreadoEn { get; }
    string? CreadoPor { get; }
    DateTimeOffset? ModificadoEn { get; }
    string? ModificadoPor { get; }
}
