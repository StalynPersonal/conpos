using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

public sealed class TerminalesTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>
{
    [Fact]
    public async Task Registro_licencia_por_caja_token_y_baja()
    {
        var http = servidor.CreateClient();
        await servidor.ConfigurarAsync();

        // Sin licencia no se registra ninguna caja.
        var sinLicencia = await Registrar(http, Guid.CreateVersion7(), await GenerarCodigoAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinLicencia.StatusCode);
        Assert.Contains("licencia", await LeerDetalle(sinLicencia), StringComparison.OrdinalIgnoreCase);

        // Licencia de 1 caja.
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 1), CancellationToken.None));

        var codigo = await GenerarCodigoAsync();
        var cajaId = Guid.CreateVersion7();
        var respuesta = await Registrar(http, cajaId, codigo);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var registrada = (await respuesta.Content.ReadFromJsonAsync<RegistrarTerminalResponse>())!;
        Assert.Equal(1, registrada.Numero);
        Assert.False(string.IsNullOrWhiteSpace(registrada.Secreto));
        Assert.Equal("101000000", registrada.Configuracion.Empresa.Rnc);
        Assert.Contains(registrada.Configuracion.Usuarios, u => u.NombreUsuario == ServidorPruebas.AdminUsuario && u.HashContrasena.StartsWith("pbkdf2"));
        Assert.Equal(5, registrada.Configuracion.Roles.Count);   // Administrador, Supervisor, Cajero, Almacén y Soporte

        // El mismo código no sirve dos veces.
        var codigoRepetido = await Registrar(http, Guid.CreateVersion7(), codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, codigoRepetido.StatusCode);
        Assert.Contains("ya fue usado", await LeerDetalle(codigoRepetido));

        // Licencia agotada: 1 de 1.
        var agotada = await Registrar(http, Guid.CreateVersion7(), await GenerarCodigoAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, agotada.StatusCode);
        Assert.Contains("Licencia agotada", await LeerDetalle(agotada));

        // Token con el secreto correcto / incorrecto.
        var tokenMalo = await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(cajaId, "secreto-falso", "0.1.0"));
        Assert.Equal(HttpStatusCode.Unauthorized, tokenMalo.StatusCode);

        var tokenBueno = await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(cajaId, registrada.Secreto, "0.1.1"));
        Assert.Equal(HttpStatusCode.OK, tokenBueno.StatusCode);
        var token = (await tokenBueno.Content.ReadFromJsonAsync<TokenTerminalResponse>())!;

        // La configuración exige token de caja.
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(RutasApi.ConfiguracionTerminal)).StatusCode);

        using var conToken = new HttpRequestMessage(HttpMethod.Get, RutasApi.ConfiguracionTerminal);
        conToken.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        var configuracion = await http.SendAsync(conToken);
        Assert.Equal(HttpStatusCode.OK, configuracion.StatusCode);
        Assert.Equal(1, (await configuracion.Content.ReadFromJsonAsync<ConfiguracionTerminalResponse>())!.NumeroCaja);

        // La versión informada en el token queda registrada.
        var terminales = await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None));
        Assert.Equal("0.1.1", Assert.Single(terminales).VersionApp);

        // Dar de baja: libera el puesto y el secreto deja de servir.
        await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(cajaId, CancellationToken.None));
        var despuesDeBaja = await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(cajaId, registrada.Secreto, "0.1.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, despuesDeBaja.StatusCode);

        var otraCaja = await Registrar(http, Guid.CreateVersion7(), await GenerarCodigoAsync());
        Assert.Equal(HttpStatusCode.OK, otraCaja.StatusCode);
        Assert.Equal(2, (await otraCaja.Content.ReadFromJsonAsync<RegistrarTerminalResponse>())!.Numero);
    }

    [Fact]
    public async Task Una_licencia_alterada_se_rechaza()
    {
        servidor.CreateClient();
        var original = servidor.EmitirLicencia(cajas: 2);
        var alterada = original.Replace("\"firma\": \"", "\"firma\": \"AAAA");

        var error = await Assert.ThrowsAsync<ConPOS.Comun.Dominio.Excepciones.DominioException>(() =>
            servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(alterada, CancellationToken.None)));
        Assert.Contains("licencia", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> GenerarCodigoAsync() =>
        await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First();
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal.Id, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal.Id, numero, CancellationToken.None)).Codigo;
        });

    private static Task<HttpResponseMessage> Registrar(HttpClient http, Guid terminalId, string codigo) =>
        http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(terminalId, codigo.Replace("-", "").ToLowerInvariant(), "PC-PRUEBA", "0.1.0"));

    private static async Task<string> LeerDetalle(HttpResponseMessage respuesta) =>
        (await respuesta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString() ?? string.Empty;
}

/// <summary>Reactivar una caja dada de baja por error. En su propia clase porque usa una base recién creada (registra desde cero).</summary>
public sealed class ReactivarTerminalTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>
{
    [Fact]
    public async Task Reactivar_devuelve_la_caja_dada_de_baja_por_error()
    {
        var http = servidor.CreateClient();
        await servidor.ConfigurarAsync();
        await servidor.EjecutarAsync<ILicenciaService, LicenciaDto>(s => s.CargarAsync(servidor.EmitirLicencia(cajas: 2), CancellationToken.None));

        var cajaId = Guid.CreateVersion7();
        var registrada = (await (await Registrar(http, cajaId, await GenerarCodigoAsync())).Content.ReadFromJsonAsync<RegistrarTerminalResponse>())!;

        // Baja por error y reactivación: vuelve a operar con su mismo número y secreto.
        await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(cajaId, CancellationToken.None));
        await servidor.EjecutarAsync<ITerminalService>(s => s.ReactivarAsync(cajaId, CancellationToken.None));

        var token = await http.PostAsJsonAsync(RutasApi.TokenTerminal, new TokenTerminalRequest(cajaId, registrada.Secreto, "0.1.1"));
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        var activa = (await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None)))
            .Single(t => t.Id == cajaId);
        Assert.Equal(ConPOS.Comun.Dominio.Terminales.EstadoTerminal.Activa, activa.Estado);

        // Un número no se repite en la sucursal: con la caja dada de baja, la nueva recibe otro número (no reusa el suyo)
        // y la de baja se puede volver a activar con el mismo número de antes.
        await servidor.EjecutarAsync<ITerminalService>(s => s.DarDeBajaAsync(cajaId, CancellationToken.None));
        var nuevaId = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.OK, (await Registrar(http, nuevaId, await GenerarCodigoAsync())).StatusCode);
        await servidor.EjecutarAsync<ITerminalService>(s => s.ReactivarAsync(cajaId, CancellationToken.None));

        var cajas = await servidor.EjecutarAsync<ITerminalService, IReadOnlyList<TerminalDto>>(s => s.ListarAsync(CancellationToken.None));
        var reactivada = cajas.Single(t => t.Id == cajaId);
        var nueva = cajas.Single(t => t.Id == nuevaId);
        Assert.Equal(ConPOS.Comun.Dominio.Terminales.EstadoTerminal.Activa, reactivada.Estado);
        Assert.Equal(activa.NumeroEnSucursal, reactivada.NumeroEnSucursal);
        Assert.NotEqual(reactivada.NumeroEnSucursal, nueva.NumeroEnSucursal);
    }

    private async Task<string> GenerarCodigoAsync() =>
        await servidor.EjecutarAsync<ITerminalService, string>(async s =>
        {
            var sucursal = (await s.ListarSucursalesAsync(CancellationToken.None)).First();
            var numero = (await s.ListarNumerosDisponiblesAsync(sucursal.Id, CancellationToken.None)).First().Numero;
            return (await s.GenerarCodigoRegistroAsync(sucursal.Id, numero, CancellationToken.None)).Codigo;
        });

    private static Task<HttpResponseMessage> Registrar(HttpClient http, Guid terminalId, string codigo) =>
        http.PostAsJsonAsync(RutasApi.RegistrarTerminal, new RegistrarTerminalRequest(terminalId, codigo.Replace("-", "").ToLowerInvariant(), "PC-PRUEBA", "0.1.0"));
}
