using ConPOS.Servidor.Aplicacion.Dtos;

namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Respaldos (flujo 3.23): base del servidor con pg_dump y copias de las bases de las cajas.</summary>
public interface IRespaldoService
{
    Task<ResumenRespaldosDto> ObtenerAsync(CancellationToken cancellationToken);

    Task GuardarConfiguracionAsync(GuardarConfiguracionRespaldoDto dto, CancellationToken cancellationToken);

    /// <summary>Respalda la base ahora (pg_dump), lo copia a la carpeta secundaria y borra los vencidos.</summary>
    Task<ArchivoRespaldoDto> RespaldarAhoraAsync(CancellationToken cancellationToken);

    /// <summary>Lo llama el servicio en segundo plano: respalda solo si le toca (una vez al día, a la hora indicada).</summary>
    Task<ArchivoRespaldoDto?> EjecutarSiCorrespondeAsync(CancellationToken cancellationToken);

    /// <summary>Restaura la base del servidor desde un respaldo listado (pg_restore) y aplica las migraciones pendientes. Reemplaza TODO lo actual.</summary>
    Task RestaurarServidorAsync(string archivo, CancellationToken cancellationToken);

    /// <summary>Guarda la copia de la base SQLite que sube una caja (se conservan las últimas de cada caja).</summary>
    Task<ArchivoRespaldoDto> RecibirRespaldoCajaAsync(Guid terminalId, string nombre, Stream contenido, CancellationToken cancellationToken);

    /// <summary>Ruta física de un respaldo listado, para descargarlo desde el panel; null si no existe.</summary>
    Task<string?> ObtenerRutaAsync(string archivo, CancellationToken cancellationToken);
}

/// <summary>Archivos de respaldo en disco y pg_dump (lo implementa Infraestructura).</summary>
public interface IAlmacenRespaldos
{
    /// <summary>C:\ProgramData\ConPOS\Servidor\respaldos</summary>
    string CarpetaPredeterminada { get; }

    /// <summary>Ruta de pg_dump.exe encontrada (configuración, PATH o la instalación de PostgreSQL), o null.</summary>
    string? RutaPgDump { get; }

    /// <summary>Ruta de pg_restore.exe encontrada, o null.</summary>
    string? RutaPgRestore { get; }

    /// <summary>pg_dump en formato personalizado (se restaura con pg_restore).</summary>
    Task<ArchivoRespaldoDto> RespaldarBaseAsync(string carpeta, DateTimeOffset fecha, CancellationToken cancellationToken);

    /// <summary>Restaura la base del servidor con pg_restore desde un archivo .dump (reemplaza todo, en una sola transacción).</summary>
    Task RestaurarBaseAsync(string archivo, CancellationToken cancellationToken);

    void Copiar(string archivo, string carpetaDestino);

    /// <summary>Borra los respaldos del servidor con más de <paramref name="dias"/> días. Devuelve cuántos borró.</summary>
    int Depurar(string carpeta, int dias, DateTimeOffset ahora);

    IReadOnlyList<ArchivoRespaldoDto> ListarServidor(string carpeta);

    IReadOnlyList<ArchivoRespaldoDto> ListarCajas(string carpeta);

    /// <summary>Guarda la base de una caja en &lt;carpeta&gt;\cajas\caja-N y deja solo las <paramref name="conservar"/> más nuevas.</summary>
    Task<ArchivoRespaldoDto> GuardarCajaAsync(string carpeta, int numeroCaja, DateTimeOffset fecha, Stream contenido, int conservar, CancellationToken cancellationToken);

    /// <summary>Escribe (o reemplaza) un archivo de texto UTF-8, creando las carpetas que falten.</summary>
    void GuardarTexto(string ruta, string contenido);

    /// <summary>Agrega una línea a un archivo de texto; si no existe, primero escribe el encabezado.</summary>
    void AgregarLinea(string ruta, string encabezado, string linea);
}
