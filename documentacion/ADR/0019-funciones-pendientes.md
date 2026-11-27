# ADR 0019 — Funciones pendientes de la versión 1.0

**Estado:** aceptada (27/11/2026). Resuelve la lista "Funciones" de `ESTADO.md` en cuatro tandas.

## Configuración central
- La empresa guarda tres **parámetros de las cajas**: descuento máximo sin PIN, tolerancia del cierre y si se permite
  vender con existencia negativa.
- La caja pide su configuración (`GET /api/terminales/configuracion`) en cada sincronización y actualiza empresa,
  sucursal, almacén y esos parámetros. Desde que llegan del servidor (`ParametrosServidorEn`), su página Configuración
  los muestra bloqueados.
- **Existencia negativa:** la caja revisa la existencia estimada al cobrar; el servidor acepta igual lo que llega al
  sincronizar. Una caja sin conexión no sabe lo que vendieron las demás, y la venta ya se hizo.

## Búsqueda sin tildes en la caja
- La función de SQLite `conpos_plano` (minúsculas, sin tildes, ñ = n) se registra en cada conexión con un interceptor y
  se mapea con `HasDbFunction`.
- Se prefirió a una columna normalizada: no necesita migración ni recalcular datos, y con 50,000 productos la búsqueda
  sigue por debajo de 200 ms.

## Operaciones nuevas de la caja (outbox)
| Operación | Qué hace el servidor |
|---|---|
| `CotizacionAnulada` | Anula la cotización. Solo la acepta de la caja que la hizo; una facturada no se anula. |
| `ClienteNuevo` | Crea el cliente con el Id de la caja. Si el documento ya existe, guarda una **equivalencia** y no lo duplica. |
| `MovimientoCaja` tipo `PagoSuplidor` | Aplica el pago a las cuentas por pagar del suplidor; el excedente queda como gasto por clasificar. |

- **Equivalencias de clientes:** antes de procesar cada operación, el servidor cambia el `ClienteId` de la caja por el
  del cliente existente. La caja descarta su copia cuando recibe del servidor un cliente con el mismo documento.
- **Suplidores replicados:** `Suplidor` pasó a `EntidadSincronizable` (nombre y documento) para elegirlo sin conexión.
- **Ventas suspendidas:** solo locales, no se sincronizan, y se rearman con los precios del momento.

## Comprobantes
- **E33, nota de débito:** la emite el servidor desde el panel, como el E41 y el E43, con su certificado y sus rangos.
  - Así la caja no necesita secuencias E33, y es una operación de administración.
  - Requiere una venta con cliente registrado: el monto va a su cuenta por cobrar, cuyo Id es el de la nota.
  - Por eso `cuentas_cobrar` ya no tiene llave foránea a `ventas`.
- **Notas de suplidores:** registran el NCF que emite el suplidor (no son e-CF propios).
  - La de crédito rebaja la deuda y puede devolver mercancía. Si supera la deuda se rechaza: un reembolso en dinero no
    es una nota contra la deuda.
  - La de débito crea una cuenta por pagar.
- **Correo:**
  - Lo envía el servidor con el SMTP del panel, para no repetir credenciales en cada caja. La contraseña se protege con
    ASP.NET Core Data Protection.
  - La caja genera el PDF (GDI+) y lo sube. Necesita conexión: no se encola.

## Panel
- **Importar productos desde Excel:**
  - Lector `.xlsx` propio (`LectorExcel`), sin librerías, como el exportador.
  - Primero una vista previa y después la aplicación, fila por fila, con `IProductoService`: mismas reglas que el
    formulario.
  - Un producto existente solo cambia en las columnas con valor y conserva escalones, presentaciones y componentes.
- **Gráficos:** MudChart.
  - En el dashboard: últimos 14 días y hoy por caja.
  - En los reportes: la primera sección, con la primera columna de texto o fecha y la primera de montos.
- **Filtro por sucursal:** en el dashboard y en los reportes de ventas y cierres, con `ConsultasPorCajas` (las cajas de
  la sucursal). Lo central (compras, gastos, inventario) no se filtra: el inventario ya tiene su filtro por almacén.

## Robustez
- **Errores técnicos al sincronizar:** se aparta la operación con sus datos en lugar de detener la caja. Es mejor que
  reintentar sin fin, porque un fallo determinista nunca se resuelve solo y bloquea todo lo que viene detrás.
  - Las transitorias sí se reintentan.
  - La caja vuelve a mandar sus rechazadas para enterarse del reproceso: no hace falta un endpoint nuevo, porque el
    inbox idempotente ya responde "ya recibida".
- **Reloj:** se bloquea con la última medición guardada, también sin conexión. Una caja que nunca vio al servidor no
  se bloquea: no hay con qué comparar.
- **Búsqueda del panel:** `pg_trgm` es una extensión de confianza de PostgreSQL (13 o más): la crea el dueño de la base
  sin ser superusuario.
