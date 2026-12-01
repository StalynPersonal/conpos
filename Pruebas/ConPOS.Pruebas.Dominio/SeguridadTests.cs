using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Terminales;

namespace ConPOS.Pruebas.Dominio;

public sealed class HasherContrasenaTests
{
    [Fact]
    public void Verifica_la_contrasena_correcta_y_rechaza_otra()
    {
        var hash = HasherContrasena.Hash("Clave-Segura1");

        Assert.StartsWith("pbkdf2-sha256$100000$", hash);
        Assert.True(HasherContrasena.Verificar("Clave-Segura1", hash));
        Assert.False(HasherContrasena.Verificar("clave-segura1", hash));
        Assert.False(HasherContrasena.Verificar("", hash));
    }

    [Fact]
    public void La_misma_contrasena_produce_hashes_distintos_por_la_sal()
    {
        Assert.NotEqual(HasherContrasena.Hash("1234"), HasherContrasena.Hash("1234"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("texto-plano")]
    [InlineData("pbkdf2-sha256$abc$xx$yy")]
    [InlineData("pbkdf2-sha256$1000$no-base64!$no-base64!")]
    public void Un_hash_invalido_nunca_valida(string? hash)
    {
        Assert.False(HasherContrasena.Verificar("1234", hash));
    }
}

public sealed class RolYUsuarioTests
{
    [Fact]
    public void Un_rol_no_acepta_permisos_desconocidos()
    {
        Assert.Throws<DominioException>(() => new Rol("Raro", null, ["permiso.inventado"]));
    }

    [Fact]
    public void Los_roles_iniciales_incluyen_un_administrador_con_todos_los_permisos_menos_el_de_soporte()
    {
        var roles = Rol.CrearRolesIniciales();

        var admin = Assert.Single(roles, r => r.Nombre == Rol.Administrador);
        Assert.Equal(Permisos.Todos.Count - 1, admin.Permisos.Count);
        Assert.False(admin.TienePermiso(Permisos.SoporteCaja));

        // Configuración y reportes de la caja: solo el rol Soporte.
        Assert.Equal([Rol.Soporte], roles.Where(r => r.TienePermiso(Permisos.SoporteCaja)).Select(r => r.Nombre));
        Assert.Equal([Permisos.SoporteCaja], roles.Single(r => r.Nombre == Rol.Soporte).Permisos);
        Assert.True(roles.Single(r => r.Nombre == Rol.Cajero).TienePermiso(Permisos.Vender));
        Assert.False(roles.Single(r => r.Nombre == Rol.Cajero).TienePermiso(Permisos.AdminUsuarios));
    }

    [Theory]
    [InlineData("  JPerez ", "jperez")]
    [InlineData("maria.r", "maria.r")]
    public void El_usuario_se_normaliza_en_minusculas(string entrada, string esperado)
    {
        Assert.Equal(esperado, Usuario.NormalizarNombreUsuario(entrada));
    }

    [Theory]
    [InlineData("juan perez")]
    [InlineData("juan@perez")]
    [InlineData("")]
    public void El_usuario_rechaza_caracteres_no_permitidos(string entrada)
    {
        Assert.Throws<DominioException>(() => Usuario.NormalizarNombreUsuario(entrada));
    }
}

public sealed class EmpresaTests
{
    [Theory]
    [InlineData("1-01-00000-0", "101000000")]
    [InlineData("001-1234567-8", "00112345678")]
    public void Normaliza_rnc_y_cedula(string entrada, string esperado)
    {
        Assert.Equal(esperado, Empresa.NormalizarRnc(entrada));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567890")]
    [InlineData(null)]
    public void Rechaza_rnc_con_longitud_invalida(string? entrada)
    {
        Assert.Throws<DominioException>(() => Empresa.NormalizarRnc(entrada));
    }
}

public sealed class TerminalYCodigoTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void El_codigo_tiene_formato_legible_sin_caracteres_confusos()
    {
        var codigo = CodigoRegistro.Generar(Guid.NewGuid(), Ahora, TimeSpan.FromHours(24));

        Assert.Matches("^[A-HJKMNP-Z2-9]{4}-[A-HJKMNP-Z2-9]{4}$", codigo.Codigo);
        Assert.Equal(codigo.Codigo, CodigoRegistro.Normalizar(codigo.Codigo.Replace("-", "").ToLowerInvariant()));
    }

    [Fact]
    public void El_codigo_se_usa_una_sola_vez_y_vence()
    {
        var codigo = CodigoRegistro.Generar(Guid.NewGuid(), Ahora, TimeSpan.FromHours(24));

        codigo.Usar(Guid.NewGuid(), Ahora.AddHours(1));
        Assert.False(codigo.EstaVigente(Ahora.AddHours(2)));
        Assert.Throws<DominioException>(() => codigo.Usar(Guid.NewGuid(), Ahora.AddHours(2)));

        var vencido = CodigoRegistro.Generar(Guid.NewGuid(), Ahora, TimeSpan.FromHours(24));
        Assert.Throws<DominioException>(() => vencido.Usar(Guid.NewGuid(), Ahora.AddHours(25)));
    }

    [Fact]
    public void El_secreto_de_la_terminal_se_guarda_como_hash_y_deja_de_servir_al_darla_de_baja()
    {
        var secreto = Terminal.GenerarSecreto();
        var terminal = new Terminal(Guid.CreateVersion7(), 1, 1, Guid.NewGuid(), "PC-1", "0.1.0", secreto, Ahora);

        Assert.DoesNotContain(secreto, terminal.HashSecreto);
        Assert.True(terminal.VerificarSecreto(secreto));
        Assert.False(terminal.VerificarSecreto("otro"));

        terminal.DarDeBaja();
        Assert.False(terminal.VerificarSecreto(secreto));
    }
}
