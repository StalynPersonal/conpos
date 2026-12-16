namespace ConPOS.Comun.Dominio.Sincronizacion;

/// <summary>
/// Último consecutivo de cada documento que el servidor recibió de una caja. Una caja restaurada desde un respaldo
/// sigue numerando después de estos (si no, repetiría números que el servidor ya tiene).
/// </summary>
public sealed record UltimosNumerosCaja(long Venta, long Abono, long Cotizacion, long Devolucion, long Turno, long Conduce = 0);
