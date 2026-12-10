using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Seguridad;

public sealed class Rol : EntidadSincronizable
{
    public const string Administrador = "Administrador";
    public const string Supervisor = "Supervisor";
    public const string Cajero = "Cajero";
    public const string Almacen = "Almacén";
    public const string Soporte = "Soporte";

    private List<string> _permisos = [];

    private Rol() { }

    public Rol(string nombre, string? descripcion, IEnumerable<string> permisos, bool esSistema = false)
    {
        Nombre = Guardia.Texto(nombre, "El nombre del rol", 80);
        Descripcion = Guardia.TextoOpcional(descripcion, "La descripción", 250);
        EsSistema = esSistema;
        AsignarPermisos(permisos);
    }

    public string Nombre { get; private set; } = string.Empty;
    public string? Descripcion { get; private set; }
    public bool EsSistema { get; private set; }
    public IReadOnlyCollection<string> Permisos => _permisos;

    public void AsignarPermisos(IEnumerable<string> permisos)
    {
        var lista = permisos.Distinct().ToList();
        var desconocidos = lista.Where(p => !Seguridad.Permisos.Existe(p)).ToList();
        if (desconocidos.Count > 0)
        {
            throw new DominioException($"Permisos desconocidos: {string.Join(", ", desconocidos)}.");
        }

        // "Gestionar implica Ver": marcar Gestionar (o una acción) concede también el Ver de su módulo.
        _permisos = Seguridad.Permisos.Expandir(lista).ToList();
    }

    public bool TienePermiso(string permiso) => _permisos.Contains(permiso);

    /// <summary>Nombre y descripción. Un rol del sistema conserva su nombre: el código lo busca por él.</summary>
    public void Actualizar(string nombre, string? descripcion)
    {
        var limpio = Guardia.Texto(nombre, "El nombre del rol", 80);
        if (EsSistema && limpio != Nombre)
        {
            throw new DominioException($"El rol {Nombre} es del sistema: no se le puede cambiar el nombre.");
        }

        Nombre = limpio;
        Descripcion = Guardia.TextoOpcional(descripcion, "La descripción", 250);
    }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static Rol Replicar(Guid id, string nombre, IEnumerable<string> permisos, long version, bool eliminado)
    {
        var rol = new Rol(id) { Nombre = nombre, _permisos = permisos.ToList() };
        rol.EstablecerVersionReplicada(version, eliminado);
        return rol;
    }

    private Rol(Guid id) : base(id) { }

    /// <summary>
    /// Soporte técnico: configura las cajas (impresora, certificado, respaldos) y ve sus reportes. Es el único con ese
    /// permiso; no vende ni entra a la administración.
    /// </summary>
    public static Rol CrearSoporte() =>
        new(Soporte, "Configuración y reportes de las cajas (soporte técnico)", [Seguridad.Permisos.SoporteCaja], esSistema: true);

    /// <summary>Roles iniciales de toda instalación nueva.</summary>
    public static IReadOnlyList<Rol> CrearRolesIniciales() =>
    [
        new(Administrador, "Acceso total (menos configuración y reportes de la caja, que son de Soporte)",
            Seguridad.Permisos.Todos.Where(p => p != Seguridad.Permisos.SoporteCaja), esSistema: true),
        new(Supervisor, "Opera la caja y autoriza operaciones", [
            Seguridad.Permisos.Vender, Seguridad.Permisos.Cotizar, Seguridad.Permisos.VenderACredito,
            Seguridad.Permisos.AplicarDescuento, Seguridad.Permisos.Devoluciones, Seguridad.Permisos.AbrirCerrarTurno,
            Seguridad.Permisos.MovimientosDeCaja, Seguridad.Permisos.CerrarConDiferencia, Seguridad.Permisos.RecibirAbonos,
            Seguridad.Permisos.Autorizar,
            Seguridad.Permisos.ReportesVer, Seguridad.Permisos.ReportesCostos, Seguridad.Permisos.ReportesExportar,
        ], esSistema: true),
        new(Cajero, "Vende y cobra", [
            Seguridad.Permisos.Vender, Seguridad.Permisos.Cotizar, Seguridad.Permisos.VenderACredito,
            Seguridad.Permisos.AbrirCerrarTurno, Seguridad.Permisos.RecibirAbonos,
        ], esSistema: true),
        new(Almacen, "Despachos e inventario", [
            Seguridad.Permisos.DespachosVer, Seguridad.Permisos.DespachosEntregar,
            Seguridad.Permisos.InventarioVer, Seguridad.Permisos.InventarioAjustar, Seguridad.Permisos.InventarioConteos,
            Seguridad.Permisos.InventarioTransferir, Seguridad.Permisos.InventarioAlmacenes,
        ], esSistema: true),
        CrearSoporte(),
    ];
}
