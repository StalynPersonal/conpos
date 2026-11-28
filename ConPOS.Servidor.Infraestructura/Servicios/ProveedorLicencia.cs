using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Licencias;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ConPOS.Servidor.Infraestructura.Servicios;

/// <summary>Sección "Licencia" de appsettings.json.</summary>
public sealed class OpcionesLicencia
{
    public const string Seccion = "Licencia";

    /// <summary>Ruta del archivo. Por defecto: C:\ProgramData\ConPOS\Servidor\licencia.conpos</summary>
    public string? Ruta { get; set; }

    /// <summary>Clave pública del proveedor (PEM). Solo se cambia en pruebas.</summary>
    public string ClavePublica { get; set; } = ClavesProveedor.ClavePublicaPem;
}

internal sealed class ProveedorLicencia(IOptions<OpcionesLicencia> opciones, ILogger<ProveedorLicencia> logger) : IProveedorLicencia
{
    private readonly Lock _bloqueo = new();
    private DatosLicencia? _actual;
    private bool _cargada;

    private string Ruta => string.IsNullOrWhiteSpace(opciones.Value.Ruta)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ConPOS", "Servidor", "licencia.conpos")
        : opciones.Value.Ruta;

    public DatosLicencia? ObtenerActual()
    {
        lock (_bloqueo)
        {
            if (!_cargada)
            {
                _actual = LeerArchivo();
                _cargada = true;
            }

            return _actual;
        }
    }

    public DatosLicencia Verificar(string contenido) => ArchivoLicencia.Verificar(contenido, opciones.Value.ClavePublica);

    public async Task<DatosLicencia> GuardarAsync(string contenido, CancellationToken cancellationToken)
    {
        var datos = ArchivoLicencia.Verificar(contenido, opciones.Value.ClavePublica);

        Directory.CreateDirectory(Path.GetDirectoryName(Ruta)!);
        await File.WriteAllTextAsync(Ruta, contenido, cancellationToken);

        lock (_bloqueo)
        {
            _actual = datos;
            _cargada = true;
        }

        logger.LogInformation("Licencia cargada: {Cliente}, {Cajas} cajas", datos.Cliente, datos.Cajas);
        return datos;
    }

    private DatosLicencia? LeerArchivo()
    {
        if (!File.Exists(Ruta))
        {
            return null;
        }

        try
        {
            return ArchivoLicencia.Verificar(File.ReadAllText(Ruta), opciones.Value.ClavePublica);
        }
        catch (DominioException ex)
        {
            logger.LogWarning("La licencia en {Ruta} no es válida: {Motivo}", Ruta, ex.Message);
            return null;
        }
    }
}
