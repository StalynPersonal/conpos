using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Auditoria;

/// <summary>Quién hizo qué, cuándo, desde dónde y qué valores cambiaron. Nunca se modifica ni se borra.</summary>
public sealed class RegistroAuditoria : BaseEntity
{
    public const string Crear = "Crear";
    public const string Modificar = "Modificar";
    public const string Eliminar = "Eliminar";

    private RegistroAuditoria() { }

    public RegistroAuditoria(
        DateTimeOffset fecha, string? usuario, Guid? terminalId, string operacion, string entidad,
        Guid? entidadId, string? valoresAnteriores, string? valoresNuevos, string? motivo = null)
    {
        Fecha = fecha;
        Usuario = usuario;
        TerminalId = terminalId;
        Operacion = operacion;
        Entidad = entidad;
        EntidadId = entidadId;
        ValoresAnteriores = valoresAnteriores;
        ValoresNuevos = valoresNuevos;
        Motivo = motivo;
    }

    public DateTimeOffset Fecha { get; private set; }
    public string? Usuario { get; private set; }
    public Guid? TerminalId { get; private set; }
    public string Operacion { get; private set; } = string.Empty;
    public string Entidad { get; private set; } = string.Empty;
    public Guid? EntidadId { get; private set; }
    public string? ValoresAnteriores { get; private set; }
    public string? ValoresNuevos { get; private set; }
    public string? Motivo { get; private set; }
}
