namespace ConPOS.Comun.Contratos;

/// <summary>Rutas de la API que usan el servidor y las cajas.</summary>
public static class RutasApi
{
    public const string Sistema = "/api/sistema";
    public const string EstadoSistema = Sistema + "/estado";

    public const string Terminales = "/api/terminales";
    public const string RegistrarTerminal = Terminales + "/registrar";
    public const string TokenTerminal = Terminales + "/token";
    public const string ConfiguracionTerminal = Terminales + "/configuracion";

    public const string Sincronizacion = "/api/sincronizacion";

    /// <summary>POST: la caja envía su lote de operaciones pendientes (outbox).</summary>
    public const string EnviarOperaciones = Sincronizacion + "/operaciones";

    /// <summary>POST: latido de la caja al terminar.</summary>
    public const string Latido = Sincronizacion + "/latido";

    /// <summary>GET {Cambios}/{entidad}?desde=N&amp;limite=M: cambios con versión mayor que el cursor de la caja.</summary>
    public const string Cambios = Sincronizacion + "/cambios";
}

/// <summary>Entidades que la caja recibe del servidor, en el orden en que deben aplicarse.</summary>
public static class EntidadesSincronizadas
{
    public const string Unidades = "unidades";
    public const string Categorias = "categorias";
    public const string Marcas = "marcas";
    public const string ListasPrecio = "listas-precio";
    public const string Productos = "productos";
    public const string Conversiones = "conversiones";
    public const string Precios = "precios";
    public const string Roles = "roles";
    public const string Usuarios = "usuarios";
    public const string Existencias = "existencias";

    /// <summary>Orden de aplicación: los padres antes que los hijos.</summary>
    public static IReadOnlyList<string> EnOrden { get; } =
        [Unidades, Categorias, Marcas, ListasPrecio, Productos, Conversiones, Precios, Roles, Usuarios, Existencias];
}
