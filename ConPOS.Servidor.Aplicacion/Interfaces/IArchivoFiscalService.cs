namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>
/// Archivo de conservación de los e-CF (XML firmados) para el plazo legal: exportación manual a .zip por rango y
/// copia automática incremental a disco, junto a los respaldos (flujo 3.23).
/// </summary>
public interface IArchivoFiscalService
{
    /// <summary>.zip con los e-CF aceptados firmados en el rango, organizados por año\mes y con un índice CSV por mes.</summary>
    Task<byte[]> ExportarZipAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken);

    /// <summary>Copia a disco los e-CF aceptados que aún no se han archivado. Devuelve cuántos copió.</summary>
    Task<int> ArchivarNuevosAsync(CancellationToken cancellationToken);
}
