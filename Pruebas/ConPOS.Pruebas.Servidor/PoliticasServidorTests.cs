using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Políticas fijas por tipo de documento: se listan los tipos imprimibles, se guardan y se pueden vaciar.</summary>
public sealed class PoliticasServidorTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>
{
    private Task<IReadOnlyList<PoliticaDocumentoDto>> ListarAsync() =>
        servidor.EjecutarAsync<IPoliticaDocumentoService, IReadOnlyList<PoliticaDocumentoDto>>(s => s.ListarAsync(CancellationToken.None));

    [Fact]
    public async Task Lista_siempre_los_seis_tipos_imprimibles()
    {
        await servidor.ConfigurarSiFaltaAsync();

        var tipos = (await ListarAsync()).Select(p => p.Tipo).ToList();

        // Siempre los seis tipos que imprimimos, tengan o no política (el contenido no se asume: la base es compartida).
        Assert.Equal(6, tipos.Count);
        foreach (var esperado in new[]
                 {
                     TipoDocumento.Venta, TipoDocumento.Cotizacion, TipoDocumento.Conduce,
                     TipoDocumento.NotaCredito, TipoDocumento.Abono, TipoDocumento.EntregaConduce,
                 })
        {
            Assert.Contains(esperado, tipos);
        }
    }

    [Fact]
    public async Task Guarda_recorta_y_puede_vaciar_una_politica()
    {
        await servidor.ConfigurarSiFaltaAsync();

        await servidor.EjecutarAsync<IPoliticaDocumentoService>(s => s.GuardarAsync(
        [
            new PoliticaDocumentoDto(TipoDocumento.Conduce, "  Verifique la mercancía al recibir.  "),
            new PoliticaDocumentoDto(TipoDocumento.Abono, "Conserve este recibo."),
        ], CancellationToken.None));

        var guardadas = await ListarAsync();
        Assert.Equal("Verifique la mercancía al recibir.", guardadas.Single(p => p.Tipo == TipoDocumento.Conduce).Texto);
        Assert.Equal("Conserve este recibo.", guardadas.Single(p => p.Tipo == TipoDocumento.Abono).Texto);

        // Vaciar la del conduce la deja en blanco; la del abono queda intacta.
        await servidor.EjecutarAsync<IPoliticaDocumentoService>(s => s.GuardarAsync(
            [new PoliticaDocumentoDto(TipoDocumento.Conduce, "   ")], CancellationToken.None));

        var trasVaciar = await ListarAsync();
        Assert.Equal(string.Empty, trasVaciar.Single(p => p.Tipo == TipoDocumento.Conduce).Texto);
        Assert.Equal("Conserve este recibo.", trasVaciar.Single(p => p.Tipo == TipoDocumento.Abono).Texto);
    }
}
