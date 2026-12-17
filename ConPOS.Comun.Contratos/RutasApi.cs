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
    public const string RespaldoTerminal = Terminales + "/respaldo";

    public const string Sincronizacion = "/api/sincronizacion";

    /// <summary>POST: la caja envía su lote de operaciones pendientes (outbox).</summary>
    public const string EnviarOperaciones = Sincronizacion + "/operaciones";

    /// <summary>POST: latido de la caja al terminar.</summary>
    public const string Latido = Sincronizacion + "/latido";

    /// <summary>GET {Cambios}/{entidad}?desde=N&amp;limite=M: cambios con versión mayor que el cursor de la caja.</summary>
    public const string Cambios = Sincronizacion + "/cambios";

    /// <summary>GET: bloques de e-NCF activos de la caja y los parámetros de asignación que le aplican.</summary>
    public const string Secuencias = "/api/secuencias";

    /// <summary>POST: la caja pide un bloque nuevo de un tipo (asignación de secuencia e-NCF).</summary>
    public const string SolicitarSecuencia = Secuencias + "/solicitar";

    /// <summary>GET {CotizacionPorNumero}/{numero}: cotización de cualquier caja (requiere conexión).</summary>
    public const string CotizacionPorNumero = "/api/consultas/cotizaciones";

    /// <summary>GET {VentaPorENcf}/{encf}: venta de cualquier caja para una devolución (requiere conexión).</summary>
    public const string VentaPorENcf = "/api/consultas/ventas";

    /// <summary>GET {NotaCreditoPorENcf}/{encf}: nota de crédito de cualquier caja y lo que otras cajas ya usaron de ella como pago.</summary>
    public const string NotaCreditoPorENcf = "/api/consultas/notas-credito";

    /// <summary>GET {DevolucionPorNumero}/{texto}: devolución de cualquier caja por número (DEV-0101-000001) o e-NCF, para reimprimirla.</summary>
    public const string DevolucionPorNumero = "/api/consultas/devoluciones";

    /// <summary>GET {AbonoPorNumero}/{numero}: recibo de ingreso de cualquier caja (RI-0101-000001), para reimprimirlo.</summary>
    public const string AbonoPorNumero = "/api/consultas/abonos";

    /// <summary>POST: el servidor envía por correo el PDF que le manda la caja (requiere conexión).</summary>
    public const string CorreoDocumento = "/api/correo/documento";

    public const string Fiscal = "/api/fiscal";

    /// <summary>POST: la caja sube los e-CF que firmó.</summary>
    public const string EnviarComprobantes = Fiscal + "/comprobantes";

    /// <summary>POST: la caja pregunta el estado ante la DGII de sus comprobantes pendientes.</summary>
    public const string EstadosFiscales = Fiscal + "/estados";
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
    public const string Componentes = "componentes";
    public const string CodigosBarras = "codigos-barras";
    public const string ImagenesProducto = "imagenes-producto";
    public const string Precios = "precios";
    public const string Roles = "roles";
    public const string Usuarios = "usuarios";
    public const string Existencias = "existencias";
    public const string Clientes = "clientes";
    public const string CuentasCobrar = "cuentas-cobrar";
    public const string Promociones = "promociones";
    public const string Suplidores = "suplidores";
    public const string MotivosDevolucion = "motivos-devolucion";
    public const string PoliticasDocumento = "politicas-documento";
    public const string FormasPago = "formas-pago";

    /// <summary>Orden de aplicación: los padres antes que los hijos.</summary>
    public static IReadOnlyList<string> EnOrden { get; } =
        [Unidades, Categorias, Marcas, ListasPrecio, Productos, Conversiones, CodigosBarras, ImagenesProducto, Precios, Roles, Usuarios, Existencias, Clientes, CuentasCobrar, Promociones, Componentes, Suplidores, MotivosDevolucion, PoliticasDocumento, FormasPago];
}
