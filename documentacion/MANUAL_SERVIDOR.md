# ConPOS — Manual del servidor (panel de administración)

Esta es la guía del **panel de administración** de ConPOS: donde se configura el
negocio y **se ve todo** lo que ocurre en las cajas (productos, inventario,
ventas, finanzas, comprobantes fiscales y reportes consolidados).

El panel vive en el servidor. Se abre en el navegador desde el propio servidor o
desde cualquier computadora de la red local:

```
http://<IP-del-servidor>:5080/admin
```

> La **venta** se hace en la caja y nunca depende del servidor. El panel es para
> **administrar y consultar**. Lo que cambie aquí llega a las cajas en su próxima
> **sincronización**.

> Esta guía es para el **administrador/dueño**. La instalación del servidor y las
> cajas está en **[INSTALACION.md](INSTALACION.md)** (para el técnico).

---

## 1. Primer uso y acceso

La primera vez, el panel pide la **Configuración inicial**: razón social, RNC,
nombre comercial, sucursal principal y el **usuario administrador**. Luego entra
con ese usuario y contraseña.

- El **RNC** debe coincidir con el de la licencia.
- La **sucursal principal** queda con código `01`, que encabeza el número de
  factura (`FAC-0101-000001`).

### La licencia
En **Configuración → Licencia** se carga el archivo `.conpos` que entrega el
proveedor. Define **cuántas cajas** puede registrar. Debe ser del RNC de su
empresa; si no, no se carga. La tabla muestra las cajas "en uso de" el total y el
vencimiento.

---

## 2. Cómo funcionan las pantallas (igual en casi todas)

- **Listas** con "Filas por página" (10/25/50/100) y flechas para pasar de
  página. Casi todas tienen un **buscador** arriba que filtra mientras escribe
  (sin botón Buscar; no importan mayúsculas ni tildes; la **X** lo borra).
- **Crear/editar en una ventana (modal):** botón "Nuevo…"/"Registrar…" arriba de
  la lista, o el **lápiz** al final de cada fila. Los errores salen dentro de la
  ventana; "Cancelar" cierra sin guardar.
- **Estado activo/inactivo:** un **interruptor** en la lista (verde "Activo",
  rojo "Inactivo").
- Algunas pantallas son formularios completos en vez de una ventana (la ficha de
  un producto, la recepción de mercancía, las transferencias y los conteos).

---

## 3. Usuarios y permisos

Menú **Usuarios y permisos**, con dos pestañas:

### Usuarios
Botón **"Nuevo usuario"**: nombre, usuario, contraseña, **rol** y, si aplica, el
**PIN de supervisor**. El PIN solo tiene sentido en roles que autorizan
operaciones (un Cajero no lo usa).

- **"Descuento máximo %":** el tope que un supervisor puede descontar/autorizar
  **sin pedir otro PIN**. `0` = sin tope propio (sin límite).
- No puede cambiar su **propio rol** ni **desactivar su propio usuario**, ni
  dejar al negocio sin ningún administrador activo.

### Roles
Vienen roles del sistema (Administrador, Supervisor, Cajero, Almacén, Soporte)
que no se borran. Puede crear roles nuevos marcando permisos por grupo (Caja y
Administración). Un rol necesita **al menos un permiso**. Un rol con usuarios no
se puede borrar.

> Regla de descuentos: **todo descuento pide el PIN de un supervisor**, salvo que
> quien venda sea supervisor y esté dentro de su tope. Un cajero siempre pide
> PIN, aunque el descuento sea pequeño.

Los cambios de usuarios/roles llegan a las cajas al sincronizar. Quien tenga la
sesión abierta conserva los permisos con que entró hasta volver a entrar.

---

## 4. Catálogos

Menú **Catálogos** (pestañas):
- **Categorías** y **Marcas** de los productos.
- **Unidades** (UND, M, LB, KG, CAJA, ROLLO…), con la opción "se vende en
  fracciones".
- **Listas de precios:** Detalle (predeterminada, siempre activa) y Mayorista;
  puede crear más.
- **Motivos de devolución:** los que el cajero elige al devolver.

Cada uno se crea/edita en una ventana y se activa/desactiva con el interruptor.

---

## 5. Productos y precios

Menú **Productos y precios → Nuevo producto**. La ficha incluye:
- **Código**, **unidad base**, **nombre**, **categoría**, **marca**, ITBIS y
  **stock mínimo**.
- **Precios** por lista. Pulse "Agregar escalón" para precios por volumen (por
  ejemplo, un precio más bajo "desde 10 unidades") o un precio Mayorista.
- **Códigos de barras:** escriba o escanee y pulse Enter; el principal es el que
  se muestra en la caja. Un código no puede pertenecer a dos productos.
- **Presentaciones:** otra unidad que equivale a varias de la base (1 caja = 50
  unidades, 1 rollo = 100 m), con su propio código. Se mantiene **un solo
  inventario** en la unidad base.

En la ficha se ve el **costo promedio** y el **margen** de cada precio (en rojo si
queda por debajo del costo).

**Importar desde Excel:** botón "Plantilla Excel" para descargar la plantilla, y
"Importar desde Excel" para cargarla. Muestra una **vista previa** (cuántos se
crean, se actualizan y cuántos tienen error) antes de guardar. Solo cambian las
columnas con valor.

---

## 6. Inventario

Menú **Inventario**:
- **Ajuste:** entradas y salidas de stock (inventario inicial, mermas,
  correcciones) con costo y motivo. Toda variación es un **movimiento**; el stock
  nunca se sobrescribe.
- **Existencias:** cantidades y valor por producto y almacén; filtro **"Bajo
  mínimo"**.
- **Movimientos:** el historial de cada producto.
- **Conteos físicos:** cree un conteo (por almacén/categoría), registre lo
  contado y aplíquelo; el sistema calcula la diferencia y hace el ajuste. Los
  kits nunca salen en un conteo (no tienen existencia propia).
- **Almacenes:** uno por sucursal; puede crear más.
- **Transferencias entre almacenes:** la pantalla muestra el **listado** de
  transferencias con su buscador y el botón **"Nueva transferencia"**. En la
  ventana elija origen y destino y **agregue uno o varios productos** (elegir
  producto + cantidad + Agregar; se van sumando a la tabla) y envíe. La mercancía
  queda **en tránsito** hasta que el destino pulse **"Recibir"** y confirme las
  cantidades. "Anular" devuelve la mercancía al origen.

---

## 7. Clientes y suplidores

- **Clientes:** nombre, RNC/cédula, **tipo de comprobante** (E31, E32, E44, E45),
  lista de precios y **crédito** (habilitado, límite y plazo). El ícono de recibo
  abre su **estado de cuenta**.
- **Suplidores:** nombre, RNC/cédula y plazo de crédito. Un suplidor **informal**
  (persona sin comprobantes) requiere cédula/RNC: a él la empresa le emite el
  comprobante de compras **E41** y le retiene ITBIS e ISR.

---

## 8. Secuencias e-NCF (comprobantes fiscales)

Menú **Secuencias e-NCF**:
- **Rangos autorizados:** registre los rangos que autoriza la DGII (tipo, desde,
  hasta, vencimiento). Un **pool por tipo** (E31, E32, E34, E44, E45, E41, E43,
  E33…); los tipos nunca se mezclan.
- **Parámetros de asignación:** cuántos e-NCF se entregan a cada caja por tipo y
  con cuántos restantes la caja pide más.
- **Asignaciones a cajas:** qué números tiene y usó cada caja.

Cuando a una caja le quedan pocos de un tipo, al sincronizar el servidor le
asigna un **bloque nuevo exclusivo**. Si no quedan números vigentes, el panel
avisa para solicitar un rango nuevo a la DGII.

---

## 9. Cajas y sincronización

Menú **Cajas y sincronización**:
- **Registrar una caja:** elija la sucursal y **"Generar código de registro"**
  (vale 24 horas, un solo uso). En la computadora de la caja se escribe la
  dirección del servidor y ese código. Cada caja ocupa un **puesto de licencia**.
- Ve cada caja con su **última sincronización** y sus pendientes.
- **Operaciones rechazadas** (si las hay): las de negocio se corrigen en la caja;
  las de error técnico quedan apartadas y se pueden **Reprocesar**.
- **Dar de baja** una caja libera su puesto y congela su bloque de e-NCF para
  conciliarlo.

---

## 10. Ventas (consulta)

Menú **Ventas**, con pestañas **Ventas, Devoluciones, Cotizaciones y Notas de
débito**: muestra lo que enviaron las cajas (las últimas de cada tipo). Cada fila
trae su número, fecha, caja, cajero, cliente, **e-NCF**, forma de pago y total.
El tipo de comprobante se reconoce por el **prefijo del e-NCF** (E31…, E32…).

- **Nota por documento (lápiz "Nota"):** una **nota interna** que solo se ve en el
  panel; **no se imprime** en los documentos (excepto en el comprobante de
  entrega).
- **Políticas de documento** (menú aparte): un **texto fijo** de la empresa que
  **sí se imprime** en todos los documentos de un tipo (por ejemplo, condiciones
  de devolución en la factura). No forma parte del e-CF.

---

## 11. Despachos

Menú **Despachos:** los conduces generados en la caja cuando el cliente no se
lleva todo.
- **Entregar:** registre cuánto se entrega, quién recibe y su cédula. Un conduce
  puede tener varias entregas parciales hasta cerrarse.
- **Comprobante de entrega:** por cada entrega se imprime (carta o térmico) un
  comprobante para que el cliente **firme** lo recibido, con el detalle entregado
  y lo que queda pendiente. Puede agregar **observaciones** que se imprimen en ese
  comprobante.

---

## 12. Facturación electrónica

Menú **Facturación electrónica**:
- **Comprobantes:** la cola de e-CF por estado (pendiente de firma, pendiente de
  envío, aceptado, rechazado…). Filtre con los chips o el selector "Estado".
- **Configuración fiscal:** el **certificado** del servidor y el **ambiente** de
  la DGII (pruebas, certificación, producción) y el interruptor de envío.
- **Anulaciones (ANECF):** las secuencias anuladas ante la DGII.
- **Nota de débito (E33):** se emite desde la pestaña correspondiente, sobre el
  e-NCF de una venta con cliente registrado (concepto, monto, ITBIS). La firma el
  servidor.

> Sin certificado instalado, las ventas se hacen igual pero los comprobantes
> quedan **"pendientes de firma"**, y la emisión de E41/E43/E33 avisa que falta
> el certificado. El envío real a la DGII solo ocurre cuando se activa.

---

## 13. Finanzas

Menú **Finanzas** (pestañas):
- **Cuentas por cobrar:** saldos de clientes por ventas a crédito, abonos
  recientes y antigüedad de saldos.
- **Cuentas por pagar:** facturas de suplidores y sus pagos.
- **Gastos:** registre gastos por categoría; los que llegan de la caja como
  "salida" aparecen **"por clasificar"**. Un gasto menor sin comprobante del
  proveedor puede respaldarse con **E43** (lo firma el servidor).
- **Notas de suplidores:** notas de crédito/débito del suplidor que ajustan lo
  que se le debe y el inventario.

---

## 14. Compras y recepción

Menú **Compras**:
- **Órdenes de compra:** cree una orden (suplidor, almacén, productos, cantidades
  y costo esperado). Una orden "Pendiente" se **edita**; una ya recibida, no. Se
  puede **ver detalle**, **imprimir** (carta/térmico, documento interno) y
  **cancelar** (si no está recibida).
- **Recepciones:** registre la mercancía que llega (contra una orden o desde
  cero), con el comprobante del suplidor y la condición (contado o crédito). Si la
  cantidad o el costo difieren de la orden, pide **autorización**. Al recibir, el
  inventario sube y se **recalcula el costo promedio**; a crédito, crea la cuenta
  por pagar.

---

## 15. Promociones y kits

- **Promociones** (menú propio): cree ofertas (2x1/3x2, precio especial, por
  monto de factura, etc.). Se aplican **solas** en la caja, también sin conexión;
  no se acumulan. Si una oferta deja un producto bajo costo, el panel **avisa**
  pero la guarda. Puede **duplicar** una promoción (se crea una copia inactiva).
- **Kits (combos):** un producto marcado "Es un kit" con sus **componentes**. Al
  venderlo se descuentan del inventario los componentes, no el kit. **Un kit no
  puede contener otro kit.**

---

## 16. Cuadres de caja

Menú **Cuadres de caja:** aquí una persona autorizada concilia el cierre ciego
del cajero.
1. Filtre **"Pendientes de cuadre"** y elija el turno.
2. **Cuadrar:** por cada forma de pago ve lo esperado, lo que declaró el cajero y
   una casilla para lo que **usted cuenta**. La diferencia se calcula sola.
3. Si la diferencia supera la **tolerancia**, debe escribir un **motivo**.

Un turno cuadrado se puede **imprimir** (PDF carta) para firmar y archivar.

---

## 17. Reportes

Menú **Reportes:** elija el reporte y el período ("Hoy", "Este mes"…) y pulse
**Ver**. Puede exportar a **Excel** y **PDF**. Incluye ventas (por día, producto,
forma de pago, detalle vs. mayor), ganancias y márgenes, inventario y reposición,
compras, cuentas por cobrar/pagar, gastos, cierres de caja, promociones y
sincronización.

- Cuando hay varias **sucursales**, los reportes de ventas traen un selector de
  **Sucursal**.
- **Formatos de la DGII (606 y 607):** elija año y mes; genera los archivos de
  texto para la herramienta de la DGII.

---

## 18. Dashboard

Menú **Dashboard:** el resumen del día (ventas, por caja, alertas de stock bajo
mínimo) y el estado del sistema (versiones, ambiente, hora). Con varias
sucursales, un selector filtra por sucursal.

---

## 19. Configuración central

Menú **Configuración**:
- **Datos de la empresa** y **Sucursales** (cada sucursal lleva su código, que
  encabeza el número de factura de sus cajas).
- **Parámetros de las cajas:** tolerancia del cuadre, permitir o no vender con
  existencia negativa, el modo de cierre **ciego/no ciego**, y si los precios
  **incluyen el ITBIS** o se calcula "por fuera".
- **Correo saliente (SMTP):** para enviar facturas por correo desde la caja.
- **Licencia.**

---

## 20. Respaldos

Menú **Respaldos**:
- Configure una **segunda carpeta** (otro disco, red o USB) y la hora del
  respaldo diario. **"Respaldar ahora"** genera una copia al momento.
- **Bases de las cajas:** cada caja sube su respaldo más reciente al sincronizar.
- **Archivo de e-CF (conservación):** el servidor copia a disco los e-CF
  aceptados (carpeta `archivo-ecf`, por Año\Mes, con índice CSV) y permite
  descargar un `.zip` por rango de fechas. **Guarde estas copias fuera del sitio**
  durante el plazo de conservación.

---

## 21. Recomendaciones

- Cargue **productos, inventario, clientes y suplidores** antes de abrir las
  cajas.
- Mantenga **rangos e-NCF** vigentes y vigile su consumo.
- Revise a diario **Cajas y sincronización** (que todas estén al día) y los
  **cuadres de caja**.
- Confirme que los **respaldos** corren y que hay una copia **fuera del sitio**.
- Los puntos fiscales "por verificar" con la DGII (plazos, formatos 606/607)
  deben confirmarse antes de operar en producción.
