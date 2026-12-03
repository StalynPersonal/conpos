namespace ConPOS.Comun.Dominio.Seguridad;

/// <summary>Catálogo de permisos. Los roles guardan estos códigos.</summary>
public static class Permisos
{
    // Caja
    public const string Vender = "caja.vender";
    public const string Cotizar = "caja.cotizar";
    public const string VenderACredito = "caja.credito";
    public const string AplicarDescuento = "caja.descuento";
    public const string Devoluciones = "caja.devoluciones";
    public const string AbrirCerrarTurno = "caja.turno";
    public const string MovimientosDeCaja = "caja.movimientos";
    public const string CerrarConDiferencia = "caja.cierre-diferencia";
    public const string RecibirAbonos = "caja.abonos";
    public const string Autorizar = "caja.autorizar";

    /// <summary>Configuración y reportes de la caja: solo el rol Soporte (ni el administrador lo trae).</summary>
    public const string SoporteCaja = "caja.soporte";

    // Administración (servidor)
    public const string AdminProductos = "admin.productos";
    public const string AdminInventario = "admin.inventario";
    public const string AdminCompras = "admin.compras";
    public const string AdminClientes = "admin.clientes";
    public const string AdminSuplidores = "admin.suplidores";
    public const string AdminFinanzas = "admin.finanzas";
    public const string AdminDespachos = "admin.despachos";
    public const string AdminFiscal = "admin.fiscal";
    public const string AdminCajas = "admin.cajas";

    /// <summary>Cuadrar los cierres de caja en el servidor (contar el efectivo y las demás formas de pago).</summary>
    public const string CuadrarCajas = "admin.cuadres";
    public const string AdminReportes = "admin.reportes";
    public const string AdminUsuarios = "admin.usuarios";
    public const string AdminConfiguracion = "admin.configuracion";

    /// <summary>Editar las políticas fijas que se imprimen por tipo de documento.</summary>
    public const string AdminPoliticas = "admin.politicas";

    public static readonly IReadOnlyDictionary<string, string> Descripciones = new Dictionary<string, string>
    {
        [Vender] = "Vender y cobrar",
        [Cotizar] = "Crear cotizaciones",
        [VenderACredito] = "Vender a crédito",
        [AplicarDescuento] = "Aplicar descuentos",
        [Devoluciones] = "Hacer devoluciones",
        [AbrirCerrarTurno] = "Abrir y cerrar turno",
        [MovimientosDeCaja] = "Entradas, salidas y retiros de efectivo",
        [CerrarConDiferencia] = "Cerrar caja con diferencia",
        [RecibirAbonos] = "Recibir abonos de clientes",
        [Autorizar] = "Autorizar operaciones con PIN de supervisor",
        [SoporteCaja] = "Configuración y reportes de la caja (soporte técnico)",
        [AdminProductos] = "Productos y precios",
        [AdminInventario] = "Inventario",
        [AdminCompras] = "Compras",
        [AdminClientes] = "Clientes",
        [AdminSuplidores] = "Suplidores",
        [AdminFinanzas] = "Finanzas",
        [AdminDespachos] = "Despachos",
        [AdminFiscal] = "Secuencias e-NCF y facturación electrónica",
        [AdminCajas] = "Cajas y sincronización",
        [CuadrarCajas] = "Cuadrar cierres de caja",
        [AdminReportes] = "Reportes",
        [AdminUsuarios] = "Usuarios y permisos",
        [AdminConfiguracion] = "Configuración",
        [AdminPoliticas] = "Políticas de documento",
    };

    public static IReadOnlyCollection<string> Todos => (IReadOnlyCollection<string>)Descripciones.Keys;

    public static bool Existe(string codigo) => Descripciones.ContainsKey(codigo);
}
