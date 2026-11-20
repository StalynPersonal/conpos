namespace ConPOS.Comun.Dominio.Comun;

/// <summary>
/// La entidad no genera RegistroAuditoria (ej. movimientos de inventario, que ya son en sí un registro
/// inmutable de quién, cuándo y qué). Sí recibe ChangeVersion y campos de creación/modificación.
/// </summary>
public interface INoAuditable;
