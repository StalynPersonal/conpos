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
    public void Los_roles_iniciales_incluyen_un_administrador_con_todos_los_permisos()
    {
        var roles = Rol.CrearRolesIniciales();

        var admin = Assert.Single(roles, r => r.Nombre == Rol.Administrador);
        Assert.Equal(Permisos.Todos.Count, admin.Permisos.Count);
        Assert.True(admin.TienePermiso(Permisos.SoporteCaja));

        // caja.soporte no es exclusivo de Soporte: lo traen el Administrador y Soporte (y se puede asignar a cualquier rol).
        var conSoporte = roles.Where(r => r.TienePermiso(Permisos.SoporteCaja)).Select(r => r.Nombre).OrderBy(n => n);
        Assert.Equal([Rol.Administrador, Rol.Soporte], conSoporte);
        Assert.Equal([Permisos.SoporteCaja], roles.Single(r => r.Nombre == Rol.Soporte).Permisos);
        Assert.True(roles.Single(r => r.Nombre == Rol.Cajero).TienePermiso(Permisos.Vender));
        Assert.False(roles.Single(r => r.Nombre == Rol.Cajero).TienePermiso(Permisos.UsuariosVer));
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

public sealed class PermisosGranularesTests
{
    [Fact]
    public void El_catalogo_no_tiene_codigos_repetidos()
    {
        Assert.Equal(Permisos.Todos.Count, Permisos.Todos.Distinct().Count());
    }

    [Fact]
    public void Implica_y_equivalencias_solo_usan_codigos_del_catalogo()
    {
        foreach (var (origen, implicados) in Permisos.Implica)
        {
            Assert.True(Permisos.Existe(origen), $"Implica usa un origen desconocido: {origen}");
            Assert.All(implicados, i => Assert.True(Permisos.Existe(i), $"Implica apunta a un código desconocido: {i}"));
        }

        // Los códigos heredados (claves) ya NO están en el catálogo; sus equivalentes (valores) sí.
        foreach (var (viejo, nuevos) in Permisos.EquivalenciasLegado)
        {
            Assert.False(Permisos.Existe(viejo), $"El código heredado {viejo} no debe estar en el catálogo.");
            Assert.All(nuevos, n => Assert.True(Permisos.Existe(n), $"EquivalenciasLegado apunta a un código desconocido: {n}"));
        }
    }

    [Fact]
    public void Gestionar_implica_ver()
    {
        var expandido = Permisos.Expandir([Permisos.ProductosGestionar]);

        Assert.Contains(Permisos.ProductosVer, expandido);
        Assert.Contains(Permisos.ProductosGestionar, expandido);
    }

    [Fact]
    public void Una_accion_sensible_implica_el_ver_de_su_modulo()
    {
        Assert.Contains(Permisos.CajasVer, Permisos.Expandir([Permisos.CajasBaja]));
        Assert.Contains(Permisos.ClientesVer, Permisos.Expandir([Permisos.ClientesCredito]));
        Assert.Contains(Permisos.ReportesVer, Permisos.Expandir([Permisos.ReportesCostos]));
    }

    [Fact]
    public void Migrar_reparte_el_permiso_heredado_y_lo_quita()
    {
        var migrado = Permisos.Migrar([Permisos.AdminProductos]);

        Assert.DoesNotContain(Permisos.AdminProductos, migrado);   // el heredado se quita
        Assert.Contains(Permisos.ProductosVer, migrado);
        Assert.Contains(Permisos.ProductosGestionar, migrado);
        Assert.Contains(Permisos.ProductosPrecios, migrado);
        Assert.Contains(Permisos.CatalogosGestionar, migrado);
        Assert.Contains(Permisos.PromocionesGestionar, migrado);
        Assert.All(migrado, p => Assert.True(Permisos.Existe(p)));   // solo quedan códigos del catálogo
    }

    [Fact]
    public void Migrar_es_idempotente()
    {
        var unaVez = Permisos.Migrar([Permisos.AdminFiscal, Permisos.AdminCajas]);
        var dosVeces = Permisos.Migrar(unaVez);

        Assert.Equal(unaVez, dosVeces);
    }

    [Fact]
    public void Asignar_permisos_expande_gestionar_a_ver()
    {
        var rol = new Rol("Compras", null, [Permisos.ComprasOrdenesGestionar]);

        Assert.True(rol.TienePermiso(Permisos.ComprasOrdenesGestionar));
        Assert.True(rol.TienePermiso(Permisos.ComprasOrdenesVer));
    }

    [Fact]
    public void Un_permiso_heredado_ya_no_satisface_porque_los_roles_se_migran()
    {
        // Tras la Fase 5 la autorización no contempla los heredados: los roles se convierten al arrancar.
        string[] soloViejo = [Permisos.AdminProductos];

        Assert.False(Permisos.Satisface(soloViejo, Permisos.ProductosVer));
        Assert.False(Permisos.Satisface(soloViejo, Permisos.ProductosGestionar));
    }

    [Fact]
    public void Gestionar_satisface_ver_pero_solo_ver_no_satisface_gestionar()
    {
        Assert.True(Permisos.Satisface([Permisos.ProductosGestionar], Permisos.ProductosVer));
        Assert.False(Permisos.Satisface([Permisos.ProductosVer], Permisos.ProductosGestionar));
    }

    [Fact]
    public void Las_politicas_de_entrada_compuestas_no_son_asignables_y_usan_codigos_del_catalogo()
    {
        foreach (var (politica, miembros) in Permisos.Grupo.Miembros)
        {
            // La política compuesta no es un permiso del catálogo (no se asigna a roles).
            Assert.False(Permisos.Existe(politica), $"La política de entrada {politica} no debe estar en el catálogo.");
            Assert.NotEmpty(miembros);
            Assert.All(miembros, m => Assert.True(Permisos.Existe(m), $"{politica} apunta a un código desconocido: {m}"));
        }

        Assert.Equal(
            [Permisos.FinanzasCxcVer, Permisos.FinanzasCxpVer, Permisos.FinanzasGastosVer],
            Permisos.Grupo.Miembros[Permisos.Grupo.FinanzasVer]);
        Assert.Contains(Permisos.ConfiguracionLicencia, Permisos.Grupo.Miembros[Permisos.Grupo.ConfiguracionVer]);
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
        var codigo = CodigoRegistro.Generar(Guid.NewGuid(), 1, "admin", Ahora, TimeSpan.FromHours(24));

        Assert.Matches("^[A-HJKMNP-Z2-9]{4}-[A-HJKMNP-Z2-9]{4}$", codigo.Codigo);
        Assert.Equal(codigo.Codigo, CodigoRegistro.Normalizar(codigo.Codigo.Replace("-", "").ToLowerInvariant()));
    }

    [Fact]
    public void El_codigo_se_usa_una_sola_vez_y_vence()
    {
        var codigo = CodigoRegistro.Generar(Guid.NewGuid(), 1, "admin", Ahora, TimeSpan.FromHours(24));

        codigo.Usar(Guid.NewGuid(), Ahora.AddHours(1));
        Assert.False(codigo.EstaVigente(Ahora.AddHours(2)));
        Assert.Throws<DominioException>(() => codigo.Usar(Guid.NewGuid(), Ahora.AddHours(2)));

        var vencido = CodigoRegistro.Generar(Guid.NewGuid(), 1, "admin", Ahora, TimeSpan.FromHours(24));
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
