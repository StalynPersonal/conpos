namespace ConPOS.Caja.Aplicacion.Interfaces;

/// <summary>Actualización automática de la aplicación de caja desde el servidor.</summary>
public interface IActualizadorAplicacion
{
    /// <summary><c>false</c> cuando se ejecuta desde Visual Studio (no instalada): no hay actualizaciones.</summary>
    bool EstaInstalada { get; }

    /// <summary>Devuelve la versión disponible, o <c>null</c> si ya está al día.</summary>
    Task<string?> BuscarActualizacionAsync(CancellationToken cancellationToken);

    /// <summary>Descarga la versión encontrada y reinicia la aplicación. Nunca se llama en medio de una venta.</summary>
    Task DescargarYAplicarAsync(CancellationToken cancellationToken);
}
