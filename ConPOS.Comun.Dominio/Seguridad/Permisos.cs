namespace ConPOS.Comun.Dominio.Seguridad;

/// <summary>Catálogo de permisos. Los roles guardan estos códigos.</summary>
public static class Permisos
{
    // ───────────────────────── Caja ─────────────────────────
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

    // ──────────── Administración (servidor) — códigos heredados ────────────
    // Se conservan durante la transición a los permisos granulares (ADR 0020).
    // La migración reparte cada uno en sus equivalentes nuevos; se retiran en la última fase.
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

    // ───────────────── Panel — Catálogo comercial ─────────────────
    public const string ProductosVer = "productos.ver";
    public const string ProductosGestionar = "productos.gestionar";
    public const string ProductosPrecios = "productos.precios";
    public const string CatalogosVer = "catalogos.ver";
    public const string CatalogosGestionar = "catalogos.gestionar";
    public const string PromocionesVer = "promociones.ver";
    public const string PromocionesGestionar = "promociones.gestionar";

    // ───────────────────── Panel — Inventario ─────────────────────
    public const string InventarioVer = "inventario.ver";
    public const string InventarioAjustar = "inventario.ajustar";
    public const string InventarioConteos = "inventario.conteos";
    public const string InventarioTransferir = "inventario.transferir";
    public const string InventarioAlmacenes = "inventario.almacenes";

    // ────────────────────── Panel — Compras ──────────────────────
    public const string ComprasOrdenesVer = "compras.ordenes.ver";
    public const string ComprasOrdenesGestionar = "compras.ordenes.gestionar";
    public const string ComprasRecepcionesVer = "compras.recepciones.ver";
    public const string ComprasRecepcionesGestionar = "compras.recepciones.gestionar";
    public const string ComprasVencimientosVer = "compras.vencimientos.ver";

    // ───────────────── Panel — Comercial y finanzas ─────────────────
    public const string ClientesVer = "clientes.ver";
    public const string ClientesGestionar = "clientes.gestionar";
    public const string ClientesCredito = "clientes.credito";
    public const string SuplidoresVer = "suplidores.ver";
    public const string SuplidoresGestionar = "suplidores.gestionar";
    public const string FinanzasCxcVer = "finanzas.cxc.ver";
    public const string FinanzasCxcGestionar = "finanzas.cxc.gestionar";
    public const string FinanzasCxpVer = "finanzas.cxp.ver";
    public const string FinanzasCxpGestionar = "finanzas.cxp.gestionar";
    public const string FinanzasGastosVer = "finanzas.gastos.ver";
    public const string FinanzasGastosGestionar = "finanzas.gastos.gestionar";
    public const string DespachosVer = "despachos.ver";
    public const string DespachosEntregar = "despachos.entregar";

    // ────────────────────── Panel — Fiscal ──────────────────────
    public const string SecuenciasVer = "secuencias.ver";
    public const string SecuenciasGestionar = "secuencias.gestionar";
    public const string FiscalComprobantesVer = "fiscal.comprobantes.ver";
    public const string FiscalComprobantesReenviar = "fiscal.comprobantes.reenviar";
    public const string FiscalAnulaciones = "fiscal.anulaciones";
    public const string FiscalConfiguracion = "fiscal.configuracion";

    // ────────────── Panel — Operación y administración ──────────────
    public const string CajasVer = "cajas.ver";
    public const string CajasRegistrar = "cajas.registrar";
    public const string CajasBaja = "cajas.baja";
    public const string CajasReprocesar = "cajas.reprocesar";
    public const string CuadresVer = "cuadres.ver";
    public const string CuadresCuadrar = "cuadres.cuadrar";
    public const string ReportesVer = "reportes.ver";
    public const string ReportesCostos = "reportes.costos";
    public const string ReportesExportar = "reportes.exportar";
    public const string UsuariosVer = "usuarios.ver";
    public const string UsuariosGestionar = "usuarios.gestionar";
    public const string PermisosVer = "permisos.ver";
    public const string PermisosGestionar = "permisos.gestionar";

    // ──────────────── Panel — Configuración (dividida) ────────────────
    public const string ConfiguracionEmpresa = "configuracion.empresa";
    public const string ConfiguracionParametros = "configuracion.parametros";
    public const string ConfiguracionCorreo = "configuracion.correo";
    public const string ConfiguracionLicencia = "configuracion.licencia";
    public const string RespaldosVer = "respaldos.ver";
    public const string RespaldosEjecutar = "respaldos.ejecutar";
    public const string PoliticasVer = "politicas.ver";
    public const string PoliticasGestionar = "politicas.gestionar";

    /// <summary>Un permiso del catálogo: su grupo (módulo) y su descripción legible.</summary>
    public sealed record Info(string Codigo, string Grupo, string Descripcion);

    private const string GrupoCaja = "Caja";
    private const string GrupoHeredado = "Administración (heredado)";

    /// <summary>
    /// Catálogo completo en orden de presentación. Es la fuente de verdad: de aquí salen
    /// <see cref="Descripciones"/>, <see cref="Grupos"/> y <see cref="Todos"/>.
    /// </summary>
    public static readonly IReadOnlyList<Info> Catalogo =
    [
        // Caja (sin cambios)
        new(Vender, GrupoCaja, "Vender y cobrar"),
        new(Cotizar, GrupoCaja, "Crear cotizaciones"),
        new(VenderACredito, GrupoCaja, "Vender a crédito"),
        new(AplicarDescuento, GrupoCaja, "Aplicar descuentos"),
        new(Devoluciones, GrupoCaja, "Hacer devoluciones"),
        new(AbrirCerrarTurno, GrupoCaja, "Abrir y cerrar turno"),
        new(MovimientosDeCaja, GrupoCaja, "Entradas, salidas y retiros de efectivo"),
        new(CerrarConDiferencia, GrupoCaja, "Cerrar caja con diferencia"),
        new(RecibirAbonos, GrupoCaja, "Recibir abonos de clientes"),
        new(Autorizar, GrupoCaja, "Autorizar operaciones con PIN de supervisor"),
        new(SoporteCaja, GrupoCaja, "Configuración y reportes de la caja (soporte técnico)"),

        // Catálogo comercial
        new(ProductosVer, "Productos", "Ver productos y precios"),
        new(ProductosGestionar, "Productos", "Crear y editar productos"),
        new(ProductosPrecios, "Productos", "Editar precios y listas de precio"),
        new(CatalogosVer, "Catálogos", "Ver catálogos (unidades, categorías, marcas, motivos, listas)"),
        new(CatalogosGestionar, "Catálogos", "Crear y editar catálogos"),
        new(PromocionesVer, "Promociones", "Ver promociones y kits"),
        new(PromocionesGestionar, "Promociones", "Crear y editar promociones y kits"),

        // Inventario
        new(InventarioVer, "Inventario", "Ver existencias"),
        new(InventarioAjustar, "Inventario", "Ajustar inventario"),
        new(InventarioConteos, "Inventario", "Conteos físicos"),
        new(InventarioTransferir, "Inventario", "Transferencias entre almacenes"),
        new(InventarioAlmacenes, "Inventario", "Crear y editar almacenes"),

        // Compras
        new(ComprasOrdenesVer, "Compras", "Ver órdenes de compra"),
        new(ComprasOrdenesGestionar, "Compras", "Crear y editar órdenes de compra"),
        new(ComprasRecepcionesVer, "Compras", "Ver recepciones"),
        new(ComprasRecepcionesGestionar, "Compras", "Recibir mercancía y registrar la factura del suplidor"),
        new(ComprasVencimientosVer, "Compras", "Ver vencimientos de compras"),

        // Comercial y finanzas
        new(ClientesVer, "Clientes", "Ver clientes"),
        new(ClientesGestionar, "Clientes", "Crear y editar clientes"),
        new(ClientesCredito, "Clientes", "Habilitar crédito y fijar el tope del cliente"),
        new(SuplidoresVer, "Suplidores", "Ver suplidores"),
        new(SuplidoresGestionar, "Suplidores", "Crear y editar suplidores"),
        new(FinanzasCxcVer, "Finanzas", "Ver cuentas por cobrar"),
        new(FinanzasCxcGestionar, "Finanzas", "Registrar cobros"),
        new(FinanzasCxpVer, "Finanzas", "Ver cuentas por pagar"),
        new(FinanzasCxpGestionar, "Finanzas", "Registrar pagos a suplidores"),
        new(FinanzasGastosVer, "Finanzas", "Ver gastos"),
        new(FinanzasGastosGestionar, "Finanzas", "Registrar gastos"),
        new(DespachosVer, "Despachos", "Ver conduces"),
        new(DespachosEntregar, "Despachos", "Registrar entregas y su comprobante firmado"),

        // Fiscal
        new(SecuenciasVer, "Secuencias e-NCF", "Ver secuencias e-NCF"),
        new(SecuenciasGestionar, "Secuencias e-NCF", "Registrar rangos, asignaciones, conciliación y ANECF"),
        new(FiscalComprobantesVer, "Facturación electrónica", "Ver estados de los e-CF ante la DGII"),
        new(FiscalComprobantesReenviar, "Facturación electrónica", "Reenviar o reprocesar comprobantes rechazados"),
        new(FiscalAnulaciones, "Facturación electrónica", "Enviar anulaciones (ANECF) a la DGII"),
        new(FiscalConfiguracion, "Facturación electrónica", "Certificado, ambiente DGII y envío automático"),

        // Operación y administración
        new(CajasVer, "Cajas y sincronización", "Ver cajas, estado y sincronización"),
        new(CajasRegistrar, "Cajas y sincronización", "Generar código y registrar una caja"),
        new(CajasBaja, "Cajas y sincronización", "Dar de baja una caja"),
        new(CajasReprocesar, "Cajas y sincronización", "Reprocesar operaciones rechazadas"),
        new(CuadresVer, "Cuadres", "Ver cuadres de caja"),
        new(CuadresCuadrar, "Cuadres", "Cuadrar los cierres de caja"),
        new(ReportesVer, "Reportes", "Ver reportes"),
        new(ReportesCostos, "Reportes", "Ver costos y márgenes"),
        new(ReportesExportar, "Reportes", "Descargar Excel o PDF"),
        new(UsuariosVer, "Usuarios y permisos", "Ver usuarios"),
        new(UsuariosGestionar, "Usuarios y permisos", "Crear y editar usuarios, resetear clave y PIN"),
        new(PermisosVer, "Usuarios y permisos", "Ver roles y permisos"),
        new(PermisosGestionar, "Usuarios y permisos", "Crear y editar roles y sus permisos"),

        // Configuración
        new(ConfiguracionEmpresa, "Configuración", "Datos de la empresa y sucursales"),
        new(ConfiguracionParametros, "Configuración", "Parámetros y tolerancias de las cajas"),
        new(ConfiguracionCorreo, "Configuración", "Correo saliente (SMTP)"),
        new(ConfiguracionLicencia, "Configuración", "Cargar o cambiar la licencia"),
        new(RespaldosVer, "Respaldos", "Ver respaldos"),
        new(RespaldosEjecutar, "Respaldos", "Respaldar y restaurar"),
        new(PoliticasVer, "Políticas de documento", "Ver políticas de documento"),
        new(PoliticasGestionar, "Políticas de documento", "Editar las políticas que se imprimen por tipo de documento"),

        // Administración (códigos heredados, a retirar en la última fase)
        new(AdminProductos, GrupoHeredado, "Productos y precios (heredado)"),
        new(AdminInventario, GrupoHeredado, "Inventario (heredado)"),
        new(AdminCompras, GrupoHeredado, "Compras (heredado)"),
        new(AdminClientes, GrupoHeredado, "Clientes (heredado)"),
        new(AdminSuplidores, GrupoHeredado, "Suplidores (heredado)"),
        new(AdminFinanzas, GrupoHeredado, "Finanzas (heredado)"),
        new(AdminDespachos, GrupoHeredado, "Despachos (heredado)"),
        new(AdminFiscal, GrupoHeredado, "Secuencias e-NCF y facturación electrónica (heredado)"),
        new(AdminCajas, GrupoHeredado, "Cajas y sincronización (heredado)"),
        new(CuadrarCajas, GrupoHeredado, "Cuadrar cierres de caja (heredado)"),
        new(AdminReportes, GrupoHeredado, "Reportes (heredado)"),
        new(AdminUsuarios, GrupoHeredado, "Usuarios y permisos (heredado)"),
        new(AdminConfiguracion, GrupoHeredado, "Configuración (heredado)"),
        new(AdminPoliticas, GrupoHeredado, "Políticas de documento (heredado)"),
    ];

    public static readonly IReadOnlyDictionary<string, string> Descripciones =
        Catalogo.ToDictionary(i => i.Codigo, i => i.Descripcion);

    /// <summary>Grupo (módulo) de cada permiso; lo usa la pantalla de Roles para agruparlos.</summary>
    public static readonly IReadOnlyDictionary<string, string> Grupos =
        Catalogo.ToDictionary(i => i.Codigo, i => i.Grupo);

    public static IReadOnlyCollection<string> Todos { get; } = Catalogo.Select(i => i.Codigo).ToList();

    /// <summary>
    /// Políticas de "entrada" compuestas: una pantalla con varias sub-áreas se abre si el usuario tiene
    /// <b>cualquiera</b> de los permisos miembros. No son permisos asignables (no están en el catálogo ni en
    /// <see cref="Todos"/>); se registran como políticas propias y las usan la página y el menú de esos módulos.
    /// </summary>
    public static class Grupo
    {
        public const string FinanzasVer = "finanzas.ver";
        public const string ConfiguracionVer = "configuracion.ver";

        public static readonly IReadOnlyDictionary<string, string[]> Miembros = new Dictionary<string, string[]>
        {
            [FinanzasVer] = [FinanzasCxcVer, FinanzasCxpVer, FinanzasGastosVer],
            [ConfiguracionVer] = [ConfiguracionEmpresa, ConfiguracionParametros, ConfiguracionCorreo, ConfiguracionLicencia],
        };
    }

    /// <summary>
    /// "Gestionar implica Ver" (y las acciones implican el Ver de su pantalla): marcar el permiso de la
    /// izquierda concede también los de la derecha. Lo expande <see cref="Expandir"/> al guardar un rol.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Implica = new Dictionary<string, string[]>
    {
        [ProductosGestionar] = [ProductosVer],
        [ProductosPrecios] = [ProductosVer],
        [CatalogosGestionar] = [CatalogosVer],
        [PromocionesGestionar] = [PromocionesVer],

        [InventarioAjustar] = [InventarioVer],
        [InventarioConteos] = [InventarioVer],
        [InventarioTransferir] = [InventarioVer],
        [InventarioAlmacenes] = [InventarioVer],

        [ComprasOrdenesGestionar] = [ComprasOrdenesVer],
        [ComprasRecepcionesGestionar] = [ComprasRecepcionesVer],

        [ClientesGestionar] = [ClientesVer],
        [ClientesCredito] = [ClientesVer],
        [SuplidoresGestionar] = [SuplidoresVer],
        [FinanzasCxcGestionar] = [FinanzasCxcVer],
        [FinanzasCxpGestionar] = [FinanzasCxpVer],
        [FinanzasGastosGestionar] = [FinanzasGastosVer],
        [DespachosEntregar] = [DespachosVer],

        [SecuenciasGestionar] = [SecuenciasVer],
        [FiscalComprobantesReenviar] = [FiscalComprobantesVer],

        [CajasRegistrar] = [CajasVer],
        [CajasBaja] = [CajasVer],
        [CajasReprocesar] = [CajasVer],
        [CuadresCuadrar] = [CuadresVer],
        [ReportesCostos] = [ReportesVer],
        [ReportesExportar] = [ReportesVer],
        [UsuariosGestionar] = [UsuariosVer],
        [PermisosGestionar] = [PermisosVer],

        [RespaldosEjecutar] = [RespaldosVer],
        [PoliticasGestionar] = [PoliticasVer],
    };

    /// <summary>
    /// Equivalencias de migración: cada permiso heredado se reparte en los granulares nuevos.
    /// Idempotente — <see cref="Migrar"/> solo añade los que falten y conserva los heredados.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> EquivalenciasLegado = new Dictionary<string, string[]>
    {
        [AdminProductos] = [ProductosVer, ProductosGestionar, ProductosPrecios, CatalogosVer, CatalogosGestionar, PromocionesVer, PromocionesGestionar],
        [AdminInventario] = [InventarioVer, InventarioAjustar, InventarioConteos, InventarioTransferir, InventarioAlmacenes],
        [AdminCompras] = [ComprasOrdenesVer, ComprasOrdenesGestionar, ComprasRecepcionesVer, ComprasRecepcionesGestionar, ComprasVencimientosVer],
        [AdminClientes] = [ClientesVer, ClientesGestionar, ClientesCredito],
        [AdminSuplidores] = [SuplidoresVer, SuplidoresGestionar],
        [AdminFinanzas] = [FinanzasCxcVer, FinanzasCxcGestionar, FinanzasCxpVer, FinanzasCxpGestionar, FinanzasGastosVer, FinanzasGastosGestionar],
        [AdminDespachos] = [DespachosVer, DespachosEntregar],
        [AdminFiscal] = [SecuenciasVer, SecuenciasGestionar, FiscalComprobantesVer, FiscalComprobantesReenviar, FiscalAnulaciones, FiscalConfiguracion],
        [AdminCajas] = [CajasVer, CajasRegistrar, CajasBaja, CajasReprocesar],
        [CuadrarCajas] = [CuadresVer, CuadresCuadrar],
        [AdminReportes] = [ReportesVer, ReportesCostos, ReportesExportar],
        [AdminUsuarios] = [UsuariosVer, UsuariosGestionar, PermisosVer, PermisosGestionar],
        [AdminConfiguracion] = [ConfiguracionEmpresa, ConfiguracionParametros, ConfiguracionCorreo, ConfiguracionLicencia, RespaldosVer, RespaldosEjecutar],
        [AdminPoliticas] = [PoliticasVer, PoliticasGestionar],
    };

    /// <summary>
    /// Para cada permiso, el conjunto de permisos que lo satisfacen: él mismo, los que lo implican
    /// ("gestionar ⇒ ver") y los heredados equivalentes (ej. <c>admin.productos</c> satisface
    /// <c>productos.ver</c>). Así un rol con un código viejo sigue entrando a las pantallas migradas.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Satisfacen = ConstruirSatisfacen();

    private static Dictionary<string, IReadOnlySet<string>> ConstruirSatisfacen()
    {
        var mapa = Todos.ToDictionary(p => p, p => new HashSet<string> { p });

        foreach (var (origen, implicados) in Implica)
        {
            foreach (var implicado in implicados)
            {
                mapa[implicado].Add(origen);
            }
        }

        foreach (var (viejo, nuevos) in EquivalenciasLegado)
        {
            foreach (var nuevo in nuevos)
            {
                mapa[nuevo].Add(viejo);
            }
        }

        return mapa.ToDictionary(kv => kv.Key, kv => (IReadOnlySet<string>)kv.Value);
    }

    /// <summary>¿Alguno de los permisos del usuario satisface el permiso requerido?</summary>
    public static bool Satisface(IEnumerable<string> permisosDelUsuario, string permisoRequerido) =>
        Satisfacen.TryGetValue(permisoRequerido, out var aceptados) && permisosDelUsuario.Any(aceptados.Contains);

    public static bool Existe(string codigo) => Descripciones.ContainsKey(codigo);

    /// <summary>
    /// Expande un conjunto de permisos añadiendo los que cada uno implica (regla "gestionar ⇒ ver").
    /// Preserva el orden del catálogo.
    /// </summary>
    public static IReadOnlyList<string> Expandir(IEnumerable<string> permisos)
    {
        var resultado = new HashSet<string>(permisos);
        foreach (var permiso in permisos.ToList())
        {
            if (Implica.TryGetValue(permiso, out var implicados))
            {
                foreach (var implicado in implicados)
                {
                    resultado.Add(implicado);
                }
            }
        }

        return Ordenar(resultado);
    }

    /// <summary>
    /// Reparte los permisos heredados en sus equivalentes granulares, conservando los heredados.
    /// Idempotente: si ya tiene los nuevos, no cambia nada.
    /// </summary>
    public static IReadOnlyList<string> Migrar(IEnumerable<string> permisos)
    {
        var resultado = new HashSet<string>(permisos);
        foreach (var permiso in permisos.ToList())
        {
            if (EquivalenciasLegado.TryGetValue(permiso, out var nuevos))
            {
                foreach (var nuevo in nuevos)
                {
                    resultado.Add(nuevo);
                }
            }
        }

        return Ordenar(resultado);
    }

    private static IReadOnlyList<string> Ordenar(HashSet<string> permisos) =>
        Todos.Where(permisos.Contains).ToList();
}
