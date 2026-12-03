using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class PoliticaDocumentoService(
    IPoliticaDocumentoRepository politicas,
    IUnidadDeTrabajo unidadDeTrabajo) : IPoliticaDocumentoService
{
    /// <summary>Tipos de documento que el sistema imprime, en el orden en que se muestran en el panel.</summary>
    public static readonly IReadOnlyList<TipoDocumento> TiposImprimibles =
    [
        TipoDocumento.Venta,
        TipoDocumento.Cotizacion,
        TipoDocumento.Conduce,
        TipoDocumento.NotaCredito,
        TipoDocumento.Abono,
        TipoDocumento.EntregaConduce,
    ];

    public async Task<IReadOnlyList<PoliticaDocumentoDto>> ListarAsync(CancellationToken cancellationToken)
    {
        var guardadas = (await politicas.ListarAsync(cancellationToken)).ToDictionary(p => p.Tipo, p => p.Texto);
        return TiposImprimibles
            .Select(tipo => new PoliticaDocumentoDto(tipo, guardadas.GetValueOrDefault(tipo, string.Empty)))
            .ToList();
    }

    public async Task<string?> ObtenerAsync(TipoDocumento tipo, CancellationToken cancellationToken)
    {
        var politica = await politicas.ObtenerAsync(tipo, cancellationToken);
        return string.IsNullOrWhiteSpace(politica?.Texto) ? null : politica.Texto;
    }

    public async Task GuardarAsync(IReadOnlyList<PoliticaDocumentoDto> politicasNuevas, CancellationToken cancellationToken)
    {
        var cambios = false;
        foreach (var dto in politicasNuevas.Where(p => TiposImprimibles.Contains(p.Tipo)))
        {
            var limpio = (dto.Texto ?? string.Empty).Trim();
            var existente = await politicas.ObtenerAsync(dto.Tipo, cancellationToken);
            if (existente is null)
            {
                if (limpio.Length == 0)
                {
                    continue; // nada que guardar
                }

                politicas.Agregar(new PoliticaDocumento(Guid.CreateVersion7(), dto.Tipo, limpio));
            }
            else
            {
                existente.Actualizar(limpio); // vacío deja la política en blanco (no se imprime nada)
            }

            cambios = true;
        }

        if (cambios)
        {
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        }
    }
}
