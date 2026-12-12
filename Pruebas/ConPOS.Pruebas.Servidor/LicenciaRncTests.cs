using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Licencias;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>La licencia es del RNC del cliente: no se carga, ni registra cajas, en una empresa con otro RNC.</summary>
public sealed class LicenciaRncTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();   // empresa con RNC 101-00000-0
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 3), CancellationToken.None));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public void El_rnc_se_compara_solo_por_sus_digitos()
    {
        var licencia = new DatosLicencia("x", "Cliente", "101000000", 1, DateOnly.MinValue, null);
        Assert.True(licencia.EsDelRnc("101-00000-0"));
        Assert.False(licencia.EsDelRnc("130000001"));
        Assert.False(licencia.EsDelRnc(null));
    }

    [Fact]
    public async Task La_licencia_de_otro_rnc_se_rechaza_y_la_anterior_sigue()
    {
        var error = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s =>
            s.CargarAsync(servidor.EmitirLicencia(cajas: 50, rnc: "130000001", cliente: "Otra Ferretería"), CancellationToken.None)));
        Assert.Contains("130000001", error.Message);

        var actual = await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.ObtenerAsync(CancellationToken.None));
        Assert.Equal((3, "Ferretería de Pruebas", true), (actual.Cajas, actual.Cliente, actual.RncCoincide));
    }

    [Fact]
    public async Task No_se_cambia_el_rnc_de_la_empresa_a_uno_distinto_del_de_la_licencia()
    {
        var empresa = await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ObtenerAsync(CancellationToken.None));
        await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarAsync(
            new EmpresaDto(empresa.Nombre, "130000001", empresa.NombreComercial, empresa.Direccion, empresa.Telefono), CancellationToken.None)));

        // Con el mismo RNC (aunque escrito con guiones) sí se guardan los demás datos.
        var guardada = await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarAsync(
            new EmpresaDto(empresa.Nombre, "101-00000-0", empresa.NombreComercial, empresa.Direccion, "809-000-1111"), CancellationToken.None));
        Assert.Equal("809-000-1111", guardada.Telefono);
    }

    [Fact]
    public async Task Una_licencia_de_otro_rnc_puesta_a_mano_no_registra_cajas()
    {
        // Como si alguien copiara el archivo de otro negocio (sin pasar por el panel).
        await servidor.EjecutarAsync<IProveedorLicencia, DatosLicencia>(p =>
            p.GuardarAsync(servidor.EmitirLicencia(cajas: 50, rnc: "130000001", cliente: "Otra Ferretería"), CancellationToken.None));
        try
        {
            var estado = await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.ObtenerAsync(CancellationToken.None));
            Assert.False(estado.RncCoincide);

            var codigo = await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First().Id;
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal, numero, CancellationToken.None)).Codigo;
        });
            var error = await Assert.ThrowsAsync<DominioException>(() => servidor.EjecutarAsync<ITerminalService, TerminalRegistradaDto>(s =>
                s.RegistrarAsync(new RegistrarTerminalDto(Guid.NewGuid(), codigo, "PC-COPIADA", "1.0.0"), CancellationToken.None)));
            Assert.Contains("RNC", error.Message);
        }
        finally
        {
            await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 3), CancellationToken.None));
        }
    }
}
