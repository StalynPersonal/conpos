using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class ComentarioDocumentoService(
    IComentarioDocumentoRepository comentarios,
    IUnidadDeTrabajo unidadDeTrabajo) : IComentarioDocumentoService
{
    public async Task<string?> ObtenerAsync(TipoDocumento tipo, Guid documentoId, int secuencia, CancellationToken cancellationToken)
    {
        var comentario = await comentarios.ObtenerAsync(tipo, documentoId, secuencia, cancellationToken);
        return string.IsNullOrWhiteSpace(comentario?.Texto) ? null : comentario.Texto;
    }

    public async Task GuardarAsync(TipoDocumento tipo, Guid documentoId, int secuencia, string? texto, CancellationToken cancellationToken)
    {
        var limpio = (texto ?? string.Empty).Trim();
        var existente = await comentarios.ObtenerAsync(tipo, documentoId, secuencia, cancellationToken);
        if (existente is null)
        {
            if (limpio.Length == 0)
            {
                return; // nada que guardar
            }

            comentarios.Agregar(new ComentarioDocumento(Guid.CreateVersion7(), tipo, documentoId, secuencia, limpio));
        }
        else
        {
            existente.Actualizar(limpio); // vacío deja el comentario en blanco (el documento no muestra nada)
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }
}
