# ConPOS — Manual del servidor (panel de administración)

Esta guía explica, módulo por módulo y paso a paso, cómo usar el **panel de administración** de ConPOS (la dirección `/admin`). Es para el administrador o encargado del negocio: desde aquí se maneja todo lo que la caja no hace (productos, precios, inventario, compras, clientes, finanzas, facturación electrónica, reportes, usuarios y configuración). La caja solo vende; el panel es "donde se ve y se controla todo".

> La instalación del servidor y de las cajas está en el **Manual de instalación**. Aquí se asume que el servidor ya está instalado y funcionando.

---

## 1. Acceso y primer uso

1. Abra un navegador en el servidor o en cualquier PC de la red y entre a `http://<IP-del-servidor>:5080/admin` (por ejemplo `http://192.168.1.10:5080/admin`).
2. Escriba su **usuario** y **contraseña** y pulse **Entrar**.
3. La primera vez el sistema le pide la **configuración inicial**: datos de la empresa (razón social y RNC), la sucursal principal y el usuario administrador.
4. Vaya a **Configuración → Licencia** y cargue el archivo `.conpos` que le entregó el proveedor (debe ser del mismo RNC de la empresa).

Una vez dentro, verá la **barra superior** ("ConPOS · Administración", su nombre de usuario y el botón **Salir**) y, a la izquierda, el **menú lateral** con todos los módulos. El botón de tres rayas (☰) pliega o despliega el menú.

---

## 2. Cómo funcionan las pantallas (válido en casi todo el panel)

Casi todos los módulos siguen las mismas reglas. Apréndalas una vez y le sirven en todos:

- **Buscar:** arriba de cada listado hay un campo con una lupa. Escriba y la lista se filtra al instante; no distingue mayúsculas ni tildes.
- **Paginación:** al pie de cada tabla puede elegir cuántas filas ver (**10 / 25 / 50 / 100**) y pasar de página.
- **Crear algo nuevo:** el botón azul **"Nuevo…"** (arriba a la derecha, con un **+**) abre una ventana (modal) con el formulario.
- **Editar:** el icono de **lápiz** en la fila abre la misma ventana con los datos cargados. Los botones de la ventana son **Cancelar** y **Crear** / **Guardar cambios**.
- **Activar / desactivar:** el **interruptor** de la fila en **verde** = activo, en **rojo** = inactivo. Al cambiarlo sale un aviso; los cambios de catálogo llegan a las cajas cuando sincronizan.
- **Errores y avisos:** los errores de un formulario salen en **rojo dentro de la ventana**; los éxitos, en una **franja verde** o un aviso emergente.
- **Nota por documento:** en las filas de documentos (ventas, devoluciones, cotizaciones, abonos, conduces) hay un icono para escribir una **nota interna**. Solo se ve en el panel: **no se imprime** en el documento ni va en el e-CF.
- **Imprimir (PDF):** donde hay impresión, el icono rojo de PDF abre el PDF **Térmico (80 mm)**.

---

## 3. Dashboard

**Menú: Dashboard** (`/admin`). Es la pantalla de inicio; solo muestra información, no se edita nada.

Verá, de arriba abajo:

- Un **saludo** con su nombre y la fecha, y un botón **Actualizar** para recargar los datos.
- **Indicadores de hoy** (tarjetas con icono): **total vendido**, **cantidad de ventas**, **ticket promedio** y **cajas con ventas**. Si hay más de una sucursal, un selector filtra por sucursal.
- Gráficos de **ventas de los últimos 14 días** (con el total del período) y de **hoy por caja**.
- **Facturación electrónica**: cuántos e-CF están **aceptados**, **en proceso/pendientes** y **rechazados**, y el pendiente más antiguo (si tiene el permiso *Ver estados de los e-CF*).
- **Alertas** con enlaces directos: productos bajo mínimo o con existencia negativa, secuencias e-NCF por agotarse y temas fiscales pendientes.
- **Accesos rápidos** a los módulos de uso frecuente (solo los que su rol puede ver).
- Al final, **Estado del sistema**: **versión del servidor**, **versión mínima de caja**, **ambiente** (pruebas/producción) y **hora del servidor**.

Use las alertas como punto de partida del día: cada una lo lleva al módulo donde se resuelve.

---

## 4. Ventas

**Menú: Ventas** (`/admin/ventas`). Es una **consulta** de lo que las cajas enviaron (los últimos 200 de cada tipo). Pestañas: **Ventas**, **Devoluciones**, **Cotizaciones** y **Notas de débito**.

- Cada pestaña tiene su buscador, un filtro **Sucursal** (la sucursal elegida se mantiene al cambiar de pestaña) y una columna **Nota** para agregar una nota interna al documento (no se imprime).
- La columna **Caja** dice de qué sucursal y caja salió el documento (por ejemplo, *Principal · Caja 1*), porque cada sucursal tiene su propia Caja 1. En las notas de débito es la caja de la venta (la nota la emite el servidor).
- El **ojo** (columna **Ver**) abre el detalle del documento: datos (fecha, caja, cajero, cliente, comprobante, e-NCF), los artículos con cantidad, precio, descuento y total, las formas de pago (en ventas) y los totales con ITBIS.
- **Ventas:** Venta · Fecha · Caja · Cajero · Cliente · e-NCF · Forma de pago · Total.
- **Devoluciones:** incluye la caja, la venta y el e-NCF original, la nota de crédito, la forma (las nuevas: crédito a favor), el motivo y quién la autorizó.
- **Cotizaciones:** caja, cliente, quién atendió, validez y estado.

**Emitir una nota de débito (E33):** requiere el permiso *Registrar cobros y emitir notas de débito (E33)* (Finanzas); sin él, el botón no aparece.

1. Vaya a la pestaña **Notas de débito** y pulse **Emitir nota de débito**.
2. En la ventana escriba el **e-NCF de la venta** que va a modificar, el **concepto**, el **monto con ITBIS**, la **tasa de ITBIS** (18 % / 16 % / exento) y el **motivo**.
3. Pulse **Emitir**. La nota queda registrada y se envía a la cola fiscal.

---

## 5. Productos y precios

**Menú: Productos y precios** (`/admin/productos`), permiso *Ver productos* (crear/editar necesita *Crear y editar productos*; cambiar precios o importar desde Excel, *Editar precios*). Es el catálogo de productos.

En la barra superior tiene: **Catálogos** (atajo a unidades/categorías/marcas…), **Plantilla Excel**, **Importar desde Excel** y **Nuevo producto**. Abajo, filtros por **texto** (nombre, código, código de barras), **categoría** y **solo activos**. La tabla muestra una **miniatura** de la imagen (si el producto tiene), código, producto, categoría, unidad, precio de detalle, ITBIS, versión y el interruptor de estado.

**Crear un producto:**

1. Pulse **Nuevo producto**: se abre la **ficha de producto**.
2. En *Datos generales* escriba el **código**, elija la **unidad base** (se puede corregir mientras el producto no tenga movimientos: inventario, ventas, compras, cotizaciones o kits; después queda fija), el **nombre**, la **categoría**, la **marca** (opcional), el **ITBIS**, el **stock mínimo** y una **descripción**.
3. En *Precios* agregue uno o varios **escalones** (botón **Agregar escalón**): lista de precios, desde qué cantidad aplica, el **precio** (con el ITBIS incluido o sin él, **según cómo esté configurada la empresa** en Configuración → Parámetros de las cajas), una etiqueta y verá una columna de referencia (el precio **sin ITBIS** si los precios lo incluyen, o **con ITBIS** si van por fuera) y el margen. El título del recuadro y la etiqueta del campo ITBIS indican el modo activo. El costo promedio se muestra como referencia.
4. En *Presentaciones* agregue conversiones si el producto se vende en más de una unidad (por ejemplo "1 caja = 50 unidades"), con su código de barras.
5. En *Códigos de barras* agregue o escanee los códigos; marque uno como **principal**.
6. Si es un **kit (combo)**, active el switch **Es un kit** y agregue los componentes con su cantidad. Un kit puede llevar un servicio entre sus componentes (por ejemplo, la instalación), pero necesita al menos un componente con inventario.
7. Si es un **servicio** (instalación, flete, mano de obra…), active el switch **Es un servicio (no lleva inventario)**. Ver *Productos tipo servicio* más abajo.
8. El switch **Acumula puntos de fidelidad** (encendido por defecto) decide si el producto da puntos al cliente. Apáguelo en productos que no deben dar puntos (ver §22, *Puntos de fidelidad*).
9. Pulse **Guardar**.

**Productos tipo servicio (sin inventario):** un servicio se vende y se factura igual que cualquier producto (precios, descuentos, promociones, puntos, crédito y cotizaciones funcionan igual), pero **no lleva inventario**:

- La venta y la devolución **no mueven existencias** (la nota de crédito se emite normal, sin reingreso) y la caja no lo frena aunque no se permita vender en negativo.
- **No se compra** (órdenes y recepciones lo rechazan: lo que se paga por un servicio se registra como **gasto**), **no se ajusta**, **no se transfiere** y **no se cuenta**; tampoco aparece en existencias, stock mínimo ni inventario valorizado.
- **No sale en el conduce** de despacho: no hay mercancía que entregar.
- En el **e-CF** su línea va como servicio (*IndicadorBienoServicio* = 2).
- No tiene costo de inventario: su margen es el 100 %. El stock mínimo no aplica.
- Un servicio **no puede ser un kit** (ni al revés).
- **Cambiar de bien a servicio (o al revés) solo se permite si el producto no tiene existencias.** Si tiene, ajústelas a cero primero en Inventario.

En el listado, los servicios llevan la etiqueta **Servicio**.

**Imagen del producto (para la pantalla táctil de la caja):** en la ficha, el recuadro **Imagen** permite ponerle una foto al producto. Guarde primero el producto, luego pulse **Subir imagen** y elija un archivo **JPG o PNG**. El sistema la **reduce a 400 px** y la guarda optimizada para que pese poco. Con **Reemplazar** cambia la imagen y con **Quitar** la elimina. Es **una sola imagen por producto** y baja a **todas las cajas** (la usa el modo táctil del POS; ver §16). En el listado de productos la imagen aparece como miniatura.

**Editar un producto:** pulse el **lápiz** en la fila o el **nombre** del producto. Para desactivarlo, use su interruptor.

**Importar productos desde Excel:**

1. Pulse **Plantilla Excel** y llene la plantilla con sus productos.
2. Pulse **Importar desde Excel** y elija el archivo (`.xlsx`, hasta 10 MB).
3. Revise la **vista previa**: cuántos son nuevos, cuántos se actualizan y cuáles tienen error.
   La columna **Servicio** acepta *Sí* o *No* (vacío = No en los nuevos; en los existentes, no cambia). Igual que en la ficha, un producto con existencias no cambia de tipo: esa fila sale con error.
4. Pulse **Importar N producto(s)** para confirmar.

---

## 6. Promociones

**Menú: Promociones** (`/admin/promociones`), permiso *Ver promociones* (crear/editar necesita *Crear y editar promociones*). Lista las promociones con su beneficio, vigencia y estado.

**Crear una promoción:**

1. Pulse **Nueva promoción**.
2. Escriba el **nombre** (sale en el ticket) y elija el **tipo**: Precio especial, Porcentaje, Lleve N pague M, Segunda unidad, Paquete o Monto de factura. Los campos cambian según el tipo.
3. Defina la **vigencia**: fechas Desde/Hasta, horas, **días de la semana**, **listas de precios** y **sucursales** donde aplica, el **tope por venta** y la **prioridad**.
4. En *A qué aplica* elija los **productos**, **categorías** o **marcas** y complete la tabla de reglas (precio o cantidad según el tipo). El **precio de la oferta** (precio especial o precio del paquete) se captura en la misma base que los precios de los productos: dirá **con ITBIS** o **sin ITBIS** según la configuración de la empresa (*Configuración → los precios ya incluyen el ITBIS*). Si el ITBIS va **por fuera**, escriba el precio **sin** ITBIS y el sistema le suma el impuesto al vender.
5. Pulse **Crear**.

Por cada promoción puede **Duplicar** (para crear una parecida), **Editar** o cambiar su **estado** con el interruptor.

---

## 7. Catálogos

**Menú: Catálogos** (`/admin/catalogos`), permiso *Ver catálogos* (crear/editar necesita *Crear y editar catálogos*). Son las listas que alimentan a los productos. Pestañas: **Unidades**, **Categorías**, **Marcas**, **Motivos de devolución**, **Formas de pago** y **Listas de precios**.

En cada pestaña: busque, pulse **Nueva/Nuevo…** para crear, use el **lápiz** para editar y el **interruptor** para activar/desactivar.

- **Unidades:** código, nombre y si **se vende en fracciones** (para vender por peso o medida con decimales).
- **Categorías:** nombre, estado y el switch **Sus productos acumulan puntos de fidelidad**. Si se apaga, ningún producto de la categoría da puntos, aunque el producto tenga su switch encendido. La columna **Puntos** muestra "Acumula" o "No acumula".
- **Marcas**, **Motivos de devolución:** solo nombre y estado.
- **Listas de precios:** nombre y tipo (predeterminada o por cliente). La lista predeterminada no se puede desactivar.
- **Formas de pago:** nombre y **tipo** (Efectivo, Tarjeta, Transferencia, Cheque, Crédito, Nota de crédito o Puntos). Las formas de pago **no se eliminan**: solo se agregan, se editan o se desactivan. Reglas:
  - El nombre no se puede repetir (sin importar mayúsculas ni espacios).
  - Solo **tarjeta, transferencia y cheque** admiten varias formas (por ejemplo "Tarjeta Visa/MC" y "Tarjeta AMEX", o "Transferencia BHD" y "Transferencia Popular"). Efectivo, crédito, nota de crédito y puntos tienen una sola (se puede cambiar su nombre). La forma **Puntos** es el canje de puntos de fidelidad; si la empresa no usa el programa, puede desactivarla.
  - El **efectivo** no se puede desactivar. El tipo de una forma base o de una forma que ya tiene cobros no se puede cambiar.
  - El tipo decide cómo se comporta: si da cambio (solo efectivo), si pide aprobación/referencia (tarjeta, transferencia y cheque) y cómo se reporta en el e-CF y el 607.
  - Los cambios llegan a las cajas en la próxima sincronización: cada forma activa aparece como un botón al cobrar.

---

## 8. Inventario

**Menú: Inventario** (`/admin/inventario`), permiso *Ver existencias* (cada acción tiene su permiso: *Ajustar inventario*, *Conteos físicos*, *Transferencias entre almacenes* y *Crear y editar almacenes*). Arriba tiene botones a **Conteos físicos** y **Transferencias**, y la alerta de bajo mínimo / negativas. Pestañas: **Existencias**, **Ajuste** y **Almacenes**.

**Existencias:** filtre por texto, **almacén**, **bajo mínimo** o **negativas**. Cada fila muestra existencia, mínimo, costo promedio, valor y estado. El botón **Movimientos** abre el **kárdex** del producto (fecha, tipo, referencia, cantidad, costo, saldo y usuario de cada movimiento).

**Registrar un ajuste de inventario:**

1. Vaya a la pestaña **Ajuste**.
2. Elija el **producto** y el **almacén**.
3. Marque **Entrada (+)** o **Salida (−)** e indique la **cantidad**. En una entrada puede poner el **costo unitario**.
4. Escriba el **motivo** y pulse **Registrar ajuste**.

**Crear un almacén:** pestaña **Almacenes → Nuevo almacén**; elija la sucursal y el nombre.

**Editar un almacén:** en la tabla de **Almacenes**, pulse el **lápiz** de la fila. Solo se cambia el **nombre**; la sucursal y el tipo (principal o secundario) no se modifican.

### 8.1 Conteos físicos

**Dentro de Inventario → botón Conteos físicos** (`/admin/inventario/conteos`).

1. Pulse **Nuevo conteo**: elija el **almacén**, una **categoría** (opcional) y una **descripción**. Se crea y se abre su detalle.
2. En el detalle, escriba lo **contado** por producto (el sistema ya muestra lo que dice el sistema). Puede **Guardar conteo** para seguir después.
3. Cuando termine, use **Guardar y aplicar** con un **motivo**: el sistema genera los ajustes por la diferencia. También puede **Cancelar conteo**.

### 8.2 Transferencias entre almacenes

**Dentro de Inventario → botón Transferencias** (`/admin/inventario/transferencias`).

1. Pulse **Nueva transferencia**: elija **Desde** y **Hacia**, agregue productos (producto + cantidad + **Agregar**) y pulse **Enviar transferencia**. La mercancía queda **en tránsito**.
2. Cuando llegue al destino, en la fila pulse **Recibir** y confirme la **cantidad recibida** por producto (no más de lo enviado) → **Confirmar recepción**.
3. Si hace falta, **Anular** una transferencia en tránsito.

---

## 9. Compras

**Menú: Compras** (`/admin/compras`), permiso *Ver órdenes de compra* (gestionar órdenes, recibir mercancía y ver vencimientos tienen cada uno su permiso). Pestañas: **Órdenes de compra**, **Recepciones** y **Vencimientos**.

**Crear una orden de compra:**

1. En **Órdenes de compra** pulse **Nueva orden**.
2. Elija el **suplidor** (el campo deja **escribir para buscarlo** por nombre o documento) y el **almacén**, escriba **notas** si quiere y agregue las líneas (producto, cantidad y costo esperado). Al agregar un producto, el **costo esperado** se precarga con el **costo promedio** que ya tiene registrado (lo puede ajustar), el foco pasa a la **cantidad** y con **Enter** vuelve al buscador para seguir agregando.
3. Indique la **condición esperada** (contado o crédito) y el **tipo de bien o servicio (606)**. Al elegir el suplidor se sugiere la condición según su plazo de crédito. Estos dos datos se **heredan a la recepción**, para que quien recibe no tenga que conocerlos.
4. Pulse **Crear orden**. Luego puede **Ver detalle**, **Imprimir** (PDF térmico 80 mm), **Editar**, **Cancelar** o **Recibir mercancía** desde la fila.

**Registrar una recepción de mercancía:**

1. En **Recepciones** pulse **Nueva recepción** (o **Recibir mercancía** desde una orden).
2. Elija el **suplidor** (escriba para buscarlo), la **orden** (opcional) y el **almacén**.
3. Elija el **comprobante**: NCF/e-NCF del suplidor, **Emitir E41** (suplidor informal) o sin comprobante; según el caso escriba el **NCF** o revise la **retención de ISR**: con E41 se propone el **tipo de retención ISR (606)** y el **% ISR** de la ficha del suplidor; puede elegir otro tipo (al elegirlo se propone su porcentaje) o **Sin retención de ISR**, y cambiar el porcentaje. Debajo de los artículos se ve el ISR a retener aproximado. El ITBIS se le retiene completo.
4. Indique la **fecha del comprobante**, la **condición** (contado o crédito, con su vencimiento) y el **tipo de bien o servicio** (606). Si recibe **contra una orden**, estos dos vienen **heredados de la orden**. Además, **solo quien tiene el permiso de gestionar órdenes** puede cambiarlos aquí: para el usuario de almacén salen de **solo lectura** (los ve, pero no los toca).
5. En **Referencia** (opcional) puede anotar el número de conduce del suplidor o la nota de remisión.
6. Agregue los artículos recibidos (producto, cantidad y costo). En los productos que vencen, llene la columna **Vence** con la fecha de vencimiento; déjela vacía en los que no vencen.
7. Si lo recibido difiere de la orden, active **Autorizo diferencias con la orden** y escriba el **motivo**.
8. Pulse **Registrar recepción**. Entra al inventario (recalcula el costo promedio) y, si es a crédito, crea la cuenta por pagar.

**Reporte de vencimientos:** en la pestaña **Vencimientos** vea los productos recibidos con fecha de vencimiento. Filtre por **ventana** (7/15/30/60/90 días), por **almacén** e incluya o no los **ya vencidos**. Cada fila muestra el producto, la fecha, un indicador de días (en N días / vence hoy / vencido), la cantidad recibida, el suplidor y la **entrada** (número de recepción y referencia). Es una **alerta** para ir a revisar la góndola; muestra lo recibido en esa entrada, no las existencias actuales.

---

## 10. Clientes

**Menú: Clientes** (`/admin/clientes`), permiso *Ver clientes* (crear/editar necesita *Crear y editar clientes*; habilitar crédito y fijar el tope, *Habilitar crédito*). Lista con RNC/cédula, comprobante, límite de crédito, saldo y disponible.

**Crear un cliente:**

1. Pulse **Nuevo cliente**.
2. Escriba el **nombre o razón social**, el **RNC o cédula**, el **comprobante** que se le emite (E32 consumo, E31 crédito fiscal, E44 o E45), **teléfono**, **correo**, **dirección** y su **lista de precios**.
3. Para venderle a crédito, active **Crédito habilitado** e indique el **límite** y el **plazo** en días.
4. Pulse **Crear**.

**Estado de cuenta:** el icono de la fila abre una ventana con la **antigüedad de saldos**, las facturas pendientes (con atraso) y los abonos recientes del cliente.

**Puntos de fidelidad:** la columna **Puntos** muestra el saldo de puntos de cada cliente. El icono de la **estrella** en la fila abre una ventana con su historial: el saldo (y lo que vale en pesos) y cada movimiento con fecha, concepto ("Ganó en la venta", "Ganó con el abono", "Canjeó como pago", "Devolución"), documento y puntos (los canjes y devoluciones restan). Si los puntos vencen, el historial muestra un renglón **Vencieron** con los puntos perdidos y un aviso con los que **vencen en los próximos 30 días**. Ver §22 para configurar el programa.

---

## 11. Suplidores

**Menú: Suplidores** (`/admin/suplidores`), permiso *Ver suplidores* (crear/editar necesita *Crear y editar suplidores*). Lista con RNC/cédula, tipo (mercancía, gastos o ambos), comprobante (formal o informal), plazo y saldo por pagar.

**Crear un suplidor:**

1. Pulse **Nuevo suplidor**.
2. Escriba el **nombre o razón social** y el **RNC o cédula**, y elija el **tipo**: **Mercancía (compras)** si se le compra lo que se vende, **Gastos** si es un proveedor de servicios (luz, alquiler, internet...) o **Ambos**. Los de mercancía salen en Compras; los de gastos, en el campo Proveedor de Finanzas > Gastos y como "suplidor al que se le debe" en un gasto a crédito; los de ambos, en los dos. Los suplidores que ya existían quedan como Mercancía.
3. Complete **teléfono**, **correo**, **dirección** y el **plazo de crédito** en días (0 = contado).
4. Si es informal (solo mercancía o ambos), active **Informal: se le emite E41** (la empresa le emitirá el comprobante de compra) y elija su **retención de ISR por defecto**: el **tipo** (tabla del 606) y el **%**. Al elegir el tipo se propone el porcentaje: 15 % en alquileres, honorarios por servicios y otras rentas; 3 % en servicios técnicos y rentas presuntas (confírmelos con su contador). Elija **Sin retención de ISR** si no se le retiene. La lista muestra el porcentaje en la columna Comprobante.
5. Pulse **Crear**.

---

## 12. Finanzas

**Menú: Finanzas** (`/admin/finanzas`), se abre con cualquier permiso de Finanzas (*Ver cuentas por cobrar*, *Ver cuentas por pagar* o *Ver gastos*); cada pestaña se muestra según su permiso y registrar pagos o gastos necesita el *Gestionar* correspondiente. Pestañas: **Cuentas por cobrar**, **Cuentas por pagar**, **Notas de suplidores** y **Gastos**.

**Cuentas por cobrar:** tarjetas de antigüedad (por vencer, 1-30, 31-60, 61-90, +90 y total), la antigüedad por cliente y los abonos recientes. Es consulta; los abonos se registran en la caja.

**Cuentas por pagar:** tarjetas (total, vencido, vence en 7 días), filtro por suplidor y los pagos recientes. En todos los casos el **suplidor** se elige escribiendo para buscarlo por nombre o documento.

1. Para pagar una factura, pulse **Registrar pago**.
2. Elija el **suplidor** (escriba para buscarlo), el **monto**, el **método** y la **referencia**.
3. Pulse guardar; el pago se aplica a las facturas de la más antigua a la más nueva.
4. En el aviso verde pulse **Imprimir comprobante**: abre el **comprobante de pago a suplidor** (PDF carta) con el suplidor y su RNC, la forma de pago y la referencia, las **facturas pagadas** (con su monto y lo pagado a cada una), el **total pagado**, el **saldo pendiente** con el suplidor y las firmas de **Entregado por** y **Recibido por** (nombre, firma y cédula). Entrégueselo al suplidor para que lo firme y archívelo.
5. Para reimprimirlo después, en **Pagos recientes** use el ícono de **imprimir** (carta) o el de **recibo** (térmica de 80 mm). El saldo pendiente que sale es el de ese momento. No es un comprobante fiscal.

**Notas de suplidores:**

1. Pulse **Registrar nota del suplidor**.
2. Elija **nota de crédito** o **de débito**, el **suplidor**, el **NCF de la nota** y el **NCF que modifica**, la **fecha** y el **tipo 606**.
3. Si devuelve mercancía, agréguela (producto, cantidad, costo y almacén); indique **subtotal**, **ITBIS** y **motivo**, y guarde.

**Gastos:**

1. Elija el rango **Desde/Hasta** y pulse **Consultar** para ver el resumen por categoría.
2. Pulse **Registrar gasto**: elija la **categoría**, escriba la **descripción**, el **proveedor** (escriba para elegir uno de los suplidores de tipo gastos o ambos y se llena su RNC; si no está registrado, escriba el nombre y el RNC a mano: el proveedor de una sola vez no hace falta registrarlo) y su RNC/cédula, el **comprobante** (NCF del proveedor, **Emitir E43** de gasto menor, o sin comprobante), el **NCF**, el **subtotal**, el **ITBIS** y la **forma de pago**.
3. Los gastos que vienen de una salida de efectivo de la caja aparecen como **Por clasificar**: pulse **Clasificar** para completarlos.
4. El botón **Categorías** abre la lista de categorías de gasto para crear nuevas (con su tipo 606).

---

## 13. Despachos

**Menú: Despachos** (`/admin/despachos`), permiso *Ver conduces* (despachar, volver a pendiente y cerrar necesita *Despachar, volver a pendiente y cerrar conduces*). Son los **conduces**: mercancía vendida que el cliente no se llevó. Cada conduce tiene su **propio número por caja** (por ejemplo `CD-0101-000001`) y debajo se ve la venta de la que sale (`Venta FAC-0101-000008`).

Filtre por texto (número de conduce o de venta, cliente, artículo…), por **Tipo** (*Todos*, *Para envíos* o *Para entregar en almacén*) o por **Solo los que faltan por entregar**. Cada fila muestra el cliente, el tipo (**Envío** o **Entregar en almacén**), la dirección y el contacto, y el estado. Con el ícono del **ojo** se abre el conduce: ahí se despacha, se registra la entrega o se vuelve a pendiente. Si está despachado, la impresora de la fila abre el comprobante para firmar.

**Estados del conduce:** **Pendiente → Despachado → Cerrado.**

- **Pendiente:** lo crea la caja al cobrar.
- **Despachado:** salió para envío o quedó listo para retirar, con las **cantidades** que se indicaron al despachar. Aquí se imprime el **comprobante para firmar**: lleva solo lo despachado, lo que queda pendiente y espacios en blanco para el nombre, la cédula y la firma de quien recibe.
- **Cerrado:** se registró quién recibió. Es **definitivo**: no se puede cambiar. Si el cliente reclama después, se hace una devolución en la caja.

**Despachar:** abra el conduce con el ojo. En la columna **Despachar ahora** escriba cuánto sale de cada artículo (o pulse **Todo lo pendiente**), pulse **Despachar** y confirme.

**Si no se entregó** (cliente ausente, dirección errónea…): abra el conduce (ícono del ojo), pulse **Volver a pendiente**, elija el motivo y, si quiere, escriba una nota. Queda en la línea de tiempo.

**Registrar la entrega (Registrar o Cerrar):**

1. Abra el conduce con el ojo.
2. La columna **Recibió** viene llena con lo despachado; bájela si el cliente aceptó menos. Escriba **quién recibió** y su **cédula** (los dos son obligatorios).
3. Si el despacho **no llevaba todo lo pendiente**, el botón dice **Registrar**: guarda esa entrega y el conduce vuelve a **Pendiente** con el resto, para el próximo despacho.
4. Si el despacho **completaba todo lo pendiente**, el botón dice **Cerrar**: si el cliente recibió todo, el conduce queda **Cerrado**. Si recibió menos, vuelve a Pendiente con lo que faltó.

Cada despacho entregado tiene **su propio comprobante** (#1, #2…), con su fecha, lo entregado en ese viaje y quién firmó.

**Línea de tiempo:** dentro del conduce se ve cada paso, del más reciente al más antiguo, con fecha, estado y **quién lo hizo**: creación en la caja (cajero, sucursal y caja), despachos, vueltas a pendiente con su motivo y entregas con quién recibió y su cédula. No repite los artículos (están en la tabla y en el comprobante); si volvió a pendiente, arriba aparece **N intentos**. En cada entrega hay un botón para reimprimir su **comprobante** ya lleno.

---

## 14. Secuencias e-NCF

**Menú: Secuencias e-NCF** (`/admin/secuencias`), permiso *Ver secuencias e-NCF* (registrar rangos, asignaciones y conciliación necesita *Gestionar secuencias*). Pestañas: **Rangos autorizados** y **Cajas y comprobantes**.

> Las cajas **no piden e-NCF solas**: usted les asigna a mano, en *Cajas y comprobantes*, la secuencia de números de cada comprobante. Una caja nueva no puede emitir un tipo de comprobante hasta que le asigne su secuencia.

**Registrar un rango autorizado por la DGII:**

1. En **Rangos autorizados** pulse **Registrar rango autorizado**.
2. Elija el **tipo de comprobante** e indique **desde**, **hasta** y la **fecha de vencimiento**.
3. Pulse guardar. La tabla muestra cuántas secuencias hay, cuántas se asignaron, cuántas se usaron y el % de consumo.

La columna **Lo emite** dice quién usa cada tipo:

- **Caja**: E31, E32, E34, E44 y E45 se emiten en el POS. Sus números se reparten a las cajas en *Cajas y comprobantes*.
- **Panel**: E33 (nota de débito), E41 (compras) y E43 (gastos menores) se emiten aquí en el panel. Toman sus números del rango en orden, uno por comprobante; no se asignan a cajas (la columna *Asignadas* muestra "—" y *Usadas* cuenta lo que emitió el panel).

El interruptor **Solo vigentes** oculta los rangos vencidos o agotados.

Desde la fila puede:

- **Corregir** (lápiz ✏️) un rango mal digitado: cambie desde, hasta o vencimiento (el tipo no se cambia). El rango corregido debe seguir cubriendo lo ya asignado a cajas, emitido en el panel o anulado, y no puede solaparse con otro rango del mismo tipo.
- **Eliminar** (papelera), solo si todavía no se usó ningún número del rango. El sistema pregunta **«¿Está seguro?»** antes de borrarlo; con **Cancelar** no se borra nada.
- **Anular no asignados**, cuando el rango venció: anula ante la DGII (ANECF) solo los números que nadie usó; los de las cajas y los ya emitidos en el panel nunca se anulan, y lo anulado ya no se puede asignar.

**Cajas y comprobantes (asignar la secuencia de cada caja):**

1. Elija la **sucursal** en el primer desplegable y luego la **caja** en el segundo (solo muestra las cajas de esa sucursal).
2. Aparece una fila por cada comprobante que emite la caja (E31, E32, E34, E44 y E45) con su secuencia actual (**Desde–Hasta**, siguiente, restantes, vence) y los **rangos vigentes (DGII)** de ese tipo como guía.
3. Pulse el **lápiz** ✏️ de la fila. En la ventana escriba **Desde** y **Hasta** de la secuencia que usará esa caja y pulse **Guardar**. El vencimiento lo toma del rango DGII donde cae la secuencia. Si algo no es válido, el motivo aparece dentro de la misma ventana.
4. La caja recibe la secuencia en su próxima sincronización.

Si un tipo no tiene rango vigente, el lápiz sale desactivado: registre primero el rango en *Rangos autorizados*.

Reglas al guardar:

- La secuencia debe caber completa dentro de un rango autorizado y vigente del mismo tipo.
- No puede repetir números de otra caja (ni de una caja dada de baja) ni números ya anulados ante la DGII.
- Si la caja ya emitió comprobantes de esa secuencia, el **Desde** queda fijo y el **Hasta** no puede bajar de lo ya usado: solo se amplía (o recorta lo que no usó).
- **Quitar** elimina la secuencia solo si la caja todavía no emitió ningún comprobante con él. Antes de quitarla, el sistema pide confirmación.

Cuando a una caja le quedan **20 e-NCF o menos** de un tipo, arriba aparece un aviso para que amplíe su secuencia; si se queda sin ninguno, el aviso es un error (la caja no puede emitir ese comprobante hasta que lo amplíe).

En una caja **dada de baja** (active **Incluir cajas dadas de baja**) sus bloques salen **congelados** y de solo lectura: pulse **Conciliar** y luego **Anular ante la DGII** los números libres (ANECF).

---

## 15. Facturación electrónica

**Menú: Facturación electrónica** (`/admin/facturacion`), permiso *Ver comprobantes* (reenviar/reprocesar, enviar anulaciones y la configuración fiscal tienen cada uno su permiso). Arriba, unos **chips** por estado filtran la lista. Pestañas: **Comprobantes**, **Anulaciones (ANECF)** y **Configuración fiscal**.

**Comprobantes:** la lista de e-CF con su estado ante la DGII (firmado, enviado, aceptado, rechazado…), el TrackId y los mensajes. La columna **Caja** dice de qué sucursal y caja salió cada uno (por ejemplo, *Principal · Caja 1*), porque cada sucursal tiene su propia Caja 1. Filtre por texto (también por nombre de sucursal), por **sucursal** o por **estado**.

1. Para empujar los pendientes, pulse **Enviar pendientes ahora**.
2. Si uno quedó con error no final, pulse **Reintentar** en su fila.

**Anulaciones (ANECF):** la lista de anulaciones de números no usados (se originan en Secuencias). Es consulta. Estados: **Aceptada** (la DGII anuló el tramo), **Rechazada** (por ejemplo, algún número ya se había usado), **Parcial: revisar mensajes** (en naranja: la DGII anuló solo una parte, "con excepción de las secuencias del detalle", o respondió algo que el sistema no reconoce; lea los mensajes y, si hace falta, pida en Secuencias la anulación de lo que quedó) y **Sin comunicación** (se reintenta sola).

**Configuración fiscal:**

1. Elija el **ambiente de la DGII** (pruebas, certificación o producción) y el **certificado del servidor**.
2. Active **Enviar comprobantes a la DGII** cuando corresponda y pulse **Guardar**.

---

## 16. Cajas y sincronización

**Menú: Cajas y sincronización** (`/admin/cajas`), permiso *Ver cajas* (registrar una caja, darla de baja y reprocesar rechazos tienen cada uno su permiso). Muestra la tabla de cajas con su versión, **modo del POS**, última sincronización, pendientes, desfase de reloj, disco libre y alertas. El estado de la **licencia** (cajas en uso y vencimiento) se ve en **Configuración**.

**Modo del POS por caja (Clásico / Táctil):** en la columna **Modo POS** elija cómo se ve el punto de venta de cada caja (necesita el permiso de registrar cajas):

- **Clásico:** la pantalla de siempre, con búsqueda por código o código de barras (ideal con lector y teclado).
- **Táctil:** una **cuadrícula de productos con su imagen**, para tocar en una pantalla táctil; filtra por categoría y por nombre, y al tocar un producto se agrega a la venta. El carrito, los descuentos y el cobro son los mismos que en el modo clásico.

La caja aplica el cambio en su **próxima sincronización**. Para que el modo táctil luzca bien, póngales **imagen** a los productos desde su ficha (ver §5).

**Registrar una caja nueva:**

1. En **Registrar una caja nueva** elija la **sucursal**. Aparece el selector **Número de caja** con los números disponibles de esa sucursal.
2. Elija el número. El número de caja es **por sucursal** (cada sucursal tiene su Caja 1, su Caja 2, …). **Un número no se repite dentro de una sucursal:** el selector solo ofrece números **nuevos** (el menor libre y el siguiente al mayor usado). Un número que ya pertenece a una caja —activa o dada de baja— no vuelve a aparecer; para volver a usarlo primero hay que **eliminar** esa caja dada de baja (ver abajo). Normalmente se deja el menor disponible.
3. Pulse **Generar código de registro**, copie el **código** (vale por un tiempo limitado) y úselo en la caja al registrarla.

**Dar de baja una caja:** en su fila pulse el icono rojo **Dar de baja** (🚫) y confirme en el aviso. Se libera su puesto de licencia, pero la caja **conserva su número** (sigue listada como dada de baja): el número no se libera con solo darla de baja. Luego puede **reactivarla** (si fue un error) o **eliminarla** (si nunca operó). Si una operación de una caja fue rechazada por un error técnico, puede **Reprocesarla** desde el panel de operaciones rechazadas.

**Reactivar una caja dada de baja (solo si fue un error):** en la fila de una caja dada de baja aparece el icono verde **Reactivar** (↻). Vuelve a poner en servicio **esa misma** caja —mismo equipo, mismo número y credenciales— y le devuelve sus secuencias de e-NCF congeladas; ocupa de nuevo un puesto de licencia. Úselo solo cuando la baja fue un error y **no** se reinstaló el equipo. No se puede reactivar si no quedan puestos de licencia libres.

**Eliminar una caja dada de baja:** junto a *Reactivar* aparece el icono rojo **Eliminar** (🗑). Borra la caja por completo y **libera su número** para registrar otra caja en esa sucursal. Solo se permite si la caja **nunca operó** (sin ventas, sin operaciones sincronizadas y sin bloques de secuencias e-NCF); si ya operó, el sistema lo impide y conviene dejarla dada de baja. Úselo para quitar cajas que se registraron por error o de prueba.

**Recuperar una caja (equipo dañado o reinstalación):** la base de cada caja, sus respaldos y sus logs viven en `C:\ProgramData\ConPOS\Caja`, fuera de la carpeta del programa, así que reinstalar no los borra. Hay dos caminos:

- **Si conserva la base de datos** (o un respaldo): es el camino preferido. Restaure esa base en el equipo (cópiela a esa carpeta o use *Restaurar* desde la caja) y **no** hace falta darla de baja ni registrarla de nuevo: mantiene su número e historial. Al abrir avisa "se restauró desde un respaldo" y, tras **sincronizar**, vuelve a vender.
- **Si no conserva la base** (reinstalación limpia): **dé de baja** la caja perdida y registre la nueva con un **número nuevo** de la sucursal, luego sincronice. Como el número anterior ya operó, no se reutiliza; lo que la caja perdida no sincronizó se considera perdido.

---

## 17. Cuadres de caja

**Menú: Cuadres de caja** (`/admin/cuadres`), permiso *Ver cuadres* (hacer el cuadre necesita *Cuadrar los cierres de caja*). La caja cierra "a ciegas" (el cajero declara, pero no ve lo esperado); aquí se hace el **cuadre**.

1. Filtre por **estado** (pendientes de cuadre o cuadrados), **sucursal** y rango de fechas, y pulse **Buscar**.
2. En el turno a cuadrar pulse **Cuadrar**.
3. En la ventana vea, por **forma de pago** (cada forma del catálogo por separado: "Tarjeta Visa/MC" y "Tarjeta AMEX" se cuadran cada una con su lote), lo esperado, lo que declaró el cajero y escriba lo **contado**; el sistema muestra la diferencia. La tolerancia se aplica por tipo.
4. Si la diferencia supera la tolerancia, escriba el **motivo** (obligatorio).
5. Pulse **Cuadrar turno**. Después puede **Imprimir el cuadre** (PDF).

---

## 18. Reportes

**Menú: Reportes** (`/admin/reportes`), permiso *Ver reportes*. Sin *Ver costos y márgenes*, los reportes se muestran y exportan sin las columnas de costo, ganancia y margen; sin *Descargar reportes* no aparecen los botones Excel/PDF ni los formatos 606/607. A la izquierda, el catálogo de reportes por tema (ventas, ganancias y márgenes, compras, inventario, caja, finanzas, fiscales, sincronización) y el bloque de **formatos de la DGII**. A la derecha, los filtros.

**Ver un reporte:**

1. Elija el reporte en la lista de la izquierda.
2. Ajuste los filtros de la derecha: rango **Desde/Hasta** (con atajos **Hoy / Este mes / Mes pasado**), **agrupar por** día o mes, **almacén**, **sucursal** o **código**, según el reporte.
3. Pulse **Ver** para verlo en pantalla, o **Excel** / **PDF** para descargarlo.

**Puntos de fidelidad** (grupo Finanzas): por cada cliente con puntos muestra los ganados, canjeados, quitados por devoluciones, vencidos, los que vencen en los próximos 30 días, el saldo y lo que vale en pesos. El total de la columna **Valor** es lo que la empresa debe a sus clientes en puntos.

**Formatos de la DGII (606 / 607):** elija el **año** y el **mes** y pulse **606** o **607 (opcional)** para descargar el archivo del período. El **606** se envía cada mes. El **607 es opcional**: si toda la facturación es electrónica, la DGII ya recibe las ventas por los e-CF y no hay que enviar el 607 ni el 608; sirve como consulta interna o si el contador lo pide.

---

## 19. Usuarios y permisos

**Menú: Usuarios y permisos** (`/admin/usuarios`), permiso *Ver usuarios*. Pestañas: **Usuarios** y **Roles** (esta última necesita *Ver roles y permisos*).

**Cómo funcionan los permisos.** Cada módulo tiene un permiso **Ver** (entrar a la pantalla y consultar) y uno o más permisos de acción, normalmente **Gestionar** (crear, editar, eliminar) más acciones sensibles aparte. Reglas:

- **Gestionar incluye Ver**: si marca una acción, el sistema concede solo el *Ver* del mismo módulo (sale marcado y deshabilitado, no se puede quitar por separado).
- Permisos de **dinero o riesgo** van separados para poder darlos aparte: **Editar precios** (distinto de editar el producto), **Habilitar crédito** del cliente, **Ver costos y márgenes** en los reportes, **Descargar** reportes (Excel/PDF y 606/607), y la **Configuración** dividida en Empresa, Parámetros, Correo y Licencia.
- **Finanzas** y **Configuración** se abren si el usuario tiene **cualquiera** de sus sub-áreas, y dentro solo ve las pestañas o secciones de las que tiene permiso.
- El **Administrador** tiene **todos** los permisos del panel y de la caja automáticamente (incluidos los de configuración y reportes de la caja): su rol no muestra casillas, solo un aviso de "tiene todo", y hereda cualquier permiso nuevo al actualizar.
- **Configuración y reportes de la caja** (el permiso que trae el rol **Soporte**) **no es exclusivo**: es una casilla más del grupo *Caja* y puede marcarla en cualquier rol (por ejemplo, un cajero al que quiera darle también esa opción).

**Crear un usuario** (necesita *Gestionar usuarios*)**:**

1. En **Usuarios** pulse **Nuevo usuario**.
2. Escriba el **nombre completo**, el **usuario** (login) y la **contraseña**, y elija el **rol**.
3. Si es supervisor, ponga su **PIN** (o marque quitarlo); fije el **descuento máximo %** que puede aplicar.
4. Pulse **Crear**. Para cambiarle la contraseña o el rol, use el **lápiz**; para bloquearlo, el interruptor.

**Crear o editar un rol** (necesita *Gestionar roles y permisos*)**:**

1. En **Roles** pulse **Nuevo rol** (o el lápiz para editar).
2. Escriba el **nombre** y la **descripción**.
3. Marque los **permisos**: aparecen en **paneles plegables por módulo** (Caja, Productos, Inventario, Compras, Clientes, Finanzas, etc.). Dentro de cada módulo marque *Ver* y las acciones que correspondan; las que se incluyen solas (por la regla "Gestionar incluye Ver") salen marcadas y en gris.
4. Pulse guardar. Para borrar un rol use la papelera y confirme en el aviso. Los roles del sistema y los que tienen usuarios no se pueden borrar; el Administrador no puede perder **Gestionar roles y permisos** (si no, nadie podría volver a editar los roles).

**Mi cuenta (cambiar mis datos y mi contraseña).** Cualquier usuario, sin importar sus permisos, puede pulsar **su nombre** en la barra de arriba (arriba a la derecha) para abrir **Mi cuenta**. Ahí ve su **usuario** y su **rol** (que no se cambian desde aquí) y puede:

- **Guardar datos:** cambiar su **nombre completo**. El nombre nuevo aparece en la barra la próxima vez que entre.
- **Cambiar contraseña:** escribir la **contraseña actual** y la **nueva** (al menos 6 caracteres) y repetirla. Si la actual no es correcta, no se cambia.

---

## 20. Respaldos

**Menú: Respaldos** (`/admin/respaldos`), permiso *Ver respaldos* (configurar el respaldo automático y "Respaldar ahora" necesita *Respaldar y restaurar*).

**Configurar el respaldo automático:**

1. Active **Respaldar todos los días** y elija la **hora**.
2. Indique la **carpeta del respaldo** y una **copia en otro disco o red** (muy recomendable), y cuántos **días** conservar.
3. Pulse **Guardar**. Puede probarlo con **Respaldar ahora**.

En esta pantalla también puede **descargar** los respaldos de la base del servidor, los respaldos de las bases de las cajas, y el **archivo de e-CF** (conservación de los XML firmados) por rango de fechas en un `.zip`. En las dos tablas, las acciones de cada fila son iconos (descargar ⬇ y, en la base del servidor, restaurar ⟲); al pulsarlos se pide **confirmación**.

**Bases de las cajas:** cada caja sube su copia al sincronizar. La tabla muestra la **sucursal** y el número de la caja dentro de su sucursal, y el buscador filtra por **sucursal**, número de caja o nombre de archivo.

**Restaurar la base del servidor** (botón **Restaurar**, en rojo, junto a cada respaldo de la tabla *Base del servidor*; necesita *Respaldar y restaurar*): reemplaza **toda** la base de datos actual con la del respaldo elegido; lo posterior a ese respaldo se pierde y no hay vuelta atrás.

1. **Detenga las cajas** (que no estén vendiendo ni sincronizando) y conviene pulsar **Respaldar ahora** antes, para guardar el estado actual.
2. Pulse **Restaurar** en el respaldo deseado y **confirme** el aviso.
3. Al terminar, **reinicie el servicio** ConPOS (en `services.msc` o reiniciando la PC) para que todo opere sobre la base nueva.

La restauración corre en una sola transacción: si falla (por ejemplo porque una caja seguía conectada), la base queda **intacta**.

---

## 21. Políticas de documento

**Menú: Políticas de documento** (`/admin/politicas`), permiso *Ver políticas de documento* (editarlas necesita *Editar las políticas*). Un recuadro de texto por tipo de documento: **factura (E31/E32)**, **cotización**, **conduce**, **devolución/nota de crédito (E34)**, **recibo de ingreso (abono)** y **comprobante de entrega**.

1. Escriba en cada recuadro el texto que quiere que aparezca impreso en ese tipo de documento (por ejemplo condiciones o avisos).
2. Pulse **Guardar políticas**.

---

## 22. Configuración

**Menú: Configuración** (`/admin/configuracion`), se abre con cualquier permiso de Configuración. Reúne los ajustes generales en bloques, cada uno con su permiso y su botón de **Guardar**; solo ve los bloques para los que su rol tiene permiso:

- **Datos de la empresa** y **Sucursales** (permiso *Datos de la empresa y sucursales*): razón social, RNC, nombre comercial, dirección, teléfono y **correo**; y las sucursales con su **código** (2 dígitos), nombre, dirección, **teléfono** y **correo** propios. El teléfono y el correo de la sucursal salen en los tickets, las facturas y los e-CF de las cajas de esa sucursal; si se dejan vacíos se usan los de la empresa.
- **Parámetros de las cajas** (permiso *Parámetros y tolerancias*): **tolerancia del cierre** (RD$), permitir **vender con existencia negativa**, **los precios ya incluyen el ITBIS** y **mostrar lo esperado al cajero en el cierre** (contado, esperado y diferencia de cada forma de pago en la pantalla de cierre; el comprobante impreso sigue mostrando solo lo contado).
- **Puntos de fidelidad** (permiso *Parámetros y tolerancias*): active el programa e indique cuántos **puntos gana** el cliente **por cada RD$** pagado (por ejemplo 1 punto por cada RD$ 1,000), el **valor de cada punto** al canjearlo, el **mínimo para canjear** y en cuántos **meses vencen** (0 = no vencen). Reglas:
  - Solo ganan puntos los **clientes registrados** (no el consumidor final).
  - Se calculan sobre el **total con ITBIS** y en puntos enteros: lo que no llega al monto no se acumula.
  - Lo vendido **a crédito** gana puntos **cuando se paga**, con los abonos.
  - Los productos (o categorías) marcados como **no acumula puntos** no cuentan.
  - **Canje:** en la caja, la forma de pago **Puntos** paga con los puntos del cliente (puntos enteros, al menos el mínimo y no más de los que tiene). Lo pagado con puntos no gana puntos. En el e-CF y en el 607 va como *otras formas de pago*.
  - **Devoluciones:** quitan la parte devuelta de los puntos que ganó la venta.
  - **Vencimiento:** con *Vencen a los N meses* mayor que 0, los puntos ganados hace más de N meses que el cliente no ha usado se pierden. Al canjear se gastan primero los más viejos. El servidor revisa el vencimiento **cada hora** y el saldo nuevo llega a las cajas en la próxima sincronización. Si se cambia a 0, los puntos dejan de vencer y los ya vencidos vuelven al saldo.
  - Las cajas reciben el programa en la próxima sincronización.
- **Correo saliente (SMTP)** (permiso *Correo saliente*): servidor, puerto, SSL/TLS, usuario, contraseña y datos del remitente; puede **enviar una prueba**.
- **Licencia** (permiso *Cargar o cambiar la licencia*): muestra los datos de la licencia cargada y permite cargar un archivo `.conpos` nuevo.

---

## Permisos y notas finales

- Cada módulo exige su **permiso de Ver**; a un usuario solo le aparecen en el menú los módulos para los que su rol tiene ese permiso. **Dashboard** y **Ventas** los ve cualquier usuario autenticado.
- Dentro de cada pantalla, los botones de crear/editar/eliminar y las acciones sensibles aparecen solo si el rol tiene el permiso de **acción** correspondiente (por ejemplo *Crear y editar productos*, *Editar precios*, *Cuadrar los cierres de caja*). Si solo tiene *Ver*, la pantalla es de consulta.
- La **impresión en PDF térmico (80 mm)** está en Compras y Despachos; **Cuadres** genera su PDF. La **exportación a Excel/PDF** y los **formatos 606/607** están en Reportes (necesitan *Descargar reportes*).
- Todo lo que cambie en catálogos, productos, precios, clientes y usuarios llega a las cajas **cuando sincronizan**.
