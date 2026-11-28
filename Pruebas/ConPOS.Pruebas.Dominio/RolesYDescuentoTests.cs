using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;

namespace ConPOS.Pruebas.Dominio;

/// <summary>Roles editables y tope de descuento por usuario.</summary>
public sealed class RolesYDescuentoTests
{
    [Fact]
    public void Un_rol_del_sistema_cambia_su_descripcion_pero_no_su_nombre_y_uno_creado_si()
    {
        var supervisor = Rol.CrearRolesIniciales().Single(r => r.Nombre == Rol.Supervisor);
        supervisor.Actualizar(Rol.Supervisor, "Encargado de turno");
        Assert.Equal("Encargado de turno", supervisor.Descripcion);
        Assert.Throws<DominioException>(() => supervisor.Actualizar("Jefe", null));

        var creado = new Rol("Cajero senior", null, [Permisos.Vender]);
        creado.Actualizar("Cajero con descuentos", "Vende y descuenta");
        Assert.Equal("Cajero con descuentos", creado.Nombre);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.01)]
    public void El_descuento_maximo_va_de_0_a_100(double porcentaje)
    {
        var usuario = new Usuario("luis", "Luis", "hash", Guid.CreateVersion7());
        Assert.Throws<DominioException>(() => usuario.AsignarDescuentoMaximo((decimal)porcentaje));
    }

    [Fact]
    public void El_descuento_maximo_se_redondea_y_cero_o_vacio_es_sin_tope_propio()
    {
        var usuario = new Usuario("luis", "Luis", "hash", Guid.CreateVersion7());
        usuario.AsignarDescuentoMaximo(12.345m);
        Assert.Equal(12.35m, usuario.DescuentoMaximo);
        usuario.AsignarDescuentoMaximo(0);
        Assert.Null(usuario.DescuentoMaximo);
        usuario.AsignarDescuentoMaximo(7);
        usuario.AsignarDescuentoMaximo(null);
        Assert.Null(usuario.DescuentoMaximo);
    }
}
