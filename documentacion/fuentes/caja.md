# ConPOS — Manual de la caja (para el cajero)

Esta guía explica, paso a paso, cómo usar la **caja** de ConPOS (el punto de venta). Es para el cajero: entrar, abrir el turno, vender y cobrar, hacer devoluciones y cobros, mover efectivo y cerrar el turno. La caja **funciona sin conexión**: todo se guarda y sube al servidor cuando sincroniza.

---

## 1. Entrar a la caja

**Registrar la caja (una sola vez):** la primera vez que arranca una caja nueva pide registrarse.

1. En **Dirección del servidor** escriba la del servidor, por ejemplo `http://192.168.1.10:5080`.
2. En **Código de registro** escriba el código que le dio el administrador (formato `ABCD-1234`, se genera en el panel, en "Cajas y sincronización").
3. Pulse **Registrar caja**. La caja descarga el catálogo y las existencias y pasa a la pantalla de entrar.

**Iniciar sesión:**

1. Escriba su **usuario** y su **contraseña**.
2. Pulse **Entrar** (o la tecla Enter).

Debajo del logo se ven la empresa, la caja y la sucursal, y un aviso con el modo de esta caja: **Pantalla clásica** o **Pantalla táctil**. Si el administrador lo cambia en el panel, el aviso se actualiza solo al sincronizar.

---

## 2. La pantalla y cómo moverse

- **Barra superior (siempre visible):** el logo **ConPOS**, "Caja N · Sucursal", el estado del **turno**, el botón de **sincronizar** con el número de pendientes, el indicador **Servidor en línea / Sin conexión**, su nombre y el botón **Salir**.
- **Menú lateral (izquierda):** aparece como íconos y no se abre al pasar el ratón: al detenerse sobre un ícono, un **tooltip** muestra su nombre. Siempre queda en solo íconos. Tiene: **Vender**, **Ventas del turno**, **Cobros**, **Devoluciones**, **Cotizaciones**, **Movimientos de efectivo**, **Cierre**, **Estado** y (solo con permiso de soporte) **Reportes** y **Configuración**.
- **Avisos:** salen como notificaciones de color: verde (éxito), naranja (advertencia), rojo (error).
- **PIN de supervisor:** algunas acciones (cualquier descuento, devoluciones, sacar efectivo, crédito por encima del tope) piden el PIN de un supervisor. Un supervisor descuenta sin PIN hasta su propio tope.
- **Impresión:** la caja imprime siempre como indica su **Configuración** (**Térmica 80 mm** o **No imprimir (guardar PDF)**); no se pregunta al cobrar ni al reimprimir. Para reimprimir hay un solo botón con el **ícono de impresora** 🖨: con térmica sale por la impresora; con *No imprimir* se guarda el PDF y avisa dónde quedó. El PDF guarda el **mismo ticket térmico** (la caja ya no usa el formato carta).

---

## 3. Atajos de teclado

Los atajos funcionan en la pantalla **Vender**. Cada uno tiene también un botón en la fila de abajo, ordenados de F2 a F12 en dos filas parejas (F2–F7 arriba, F8–F12 debajo), todos del mismo tamaño. Mientras haya una ventana abierta, los atajos se ignoran.

Debajo de **F7**, en esa misma fila de botones, hay un botón **Calculadora** (sin tecla de función) que abre la calculadora de Windows.

| Tecla | Acción |
|---|---|
| **F2** | Buscar producto (por código o descripción) |
| **F3** | Cliente / comprobante fiscal |
| **F4** | Descuento |
| **F5** | Suspender la venta en curso |
| **F6** | Cotizar (crear cotización desde la venta) |
| **F7** | Movimientos de efectivo |
| **F8** | Cargar una cotización |
| **F9** | Ventas del turno |
| **F10** | Cancelar la venta en curso (el cierre de turno está en el menú lateral) |
| **F11** | Ventas suspendidas (recuperar) |
| **F12** | COBRAR |

Dentro de los campos y ventanas: **Enter** confirma; **Esc** quita el producto seleccionado o cierra la ventana. En la ventana de buscar producto (F2), use **↑ ↓** para moverse y **Enter** para elegir.

---

## 4. Abrir el turno

Antes de vender hay que abrir el turno con el efectivo inicial de la gaveta.

1. Cuente el efectivo que hay en la gaveta.
2. En **Fondo inicial (efectivo en la gaveta)** escriba el monto (viene propuesto un valor sugerido).
3. Pulse **Abrir turno** (o Enter). Pasa a la pantalla de Vender.

Al cerrar el turno usted cuenta el efectivo sin ver lo esperado (cierre ciego); el supervisor lo compara en el servidor (menú Cuadres).

---

## 5. Vender

**Vender** (menú o atajos) es la pantalla principal. En el modo **clásico** se organiza así: a la **izquierda**, a todo el alto, la **tabla de la venta en curso**; a la **derecha**, en columna, el **panel del cliente** arriba, debajo el **campo de código** y al fondo el **panel de totales** con **COBRAR**. Los botones de atajos van abajo. (El modo **táctil** mantiene la cuadrícula de productos a la izquierda.)

> **Dos modos de POS:** el administrador decide desde el panel si esta caja usa el modo **clásico** (buscador por código) o el **táctil** (cuadrícula de productos con imagen). El carrito, los descuentos y el cobro son iguales en ambos; solo cambia **cómo se elige el producto**. Si cambia el modo en el panel, la caja lo aplica en la siguiente sincronización (o al pulsar **Sincronizar**): la pantalla de vender cambia sola, sin perder la venta en curso, y avisa con un mensaje.

### 5.1 Agregar productos

**Modo clásico (buscador):**

- **Con el lector o el código:** el cursor está en el campo **Código o código de barras** (a la derecha, debajo del panel del cliente). Escanee o escriba el código y pulse **Enter**: se agrega al instante con **cantidad 1**, en su unidad base (o la del código escaneado). No hay botón "Agregar". Puede escribir `3*CODIGO` para 3 unidades.
- **Buscando (F2):** pulse **F2**, escriba parte del código o del nombre, muévase con **↑ ↓** y pulse **Enter** para elegir. El producto **se agrega directo** a la tabla de la venta (ya no queda "seleccionado" bajo el campo). Los **servicios** (instalación, flete…) salen con la marca **· SERVICIO** y sin existencia: no llevan inventario, así que se venden aunque no haya existencia. Si el producto tiene **varias presentaciones** (por ejemplo UND o PAQ), la columna **Unidad** de esa fila es un **desplegable**: elija ahí la presentación antes de aceptar.
- **Cambiar la cantidad:** la celda **Cant.** de cada línea es un **botón con el número**; tóquelo para abrir un **modal** donde escribe la cantidad y pulsa **Aceptar**.

**Modo táctil (cuadrícula):**

- A la **izquierda**, arriba, están los **datos del cliente** (toque el icono de persona para cambiarlo, igual que F3). Debajo, los botones de **categoría** van en una sola fila (deslícela en horizontal si hay muchas) y los productos aparecen como **mosaicos con su imagen**, nombre y precio, con **desplazamiento vertical**. **Toque un mosaico** para agregar una unidad; tóquelo varias veces para más unidades.
- A la **derecha** está **Tu carrito** (la venta en curso) en formato simple: **Producto**, **Cant.** y **Total** (toque el número de **Cant.** para cambiar la cantidad y la papelera para quitar la línea). Debajo del carrito está el **escáner de código de barras**: escanee o escriba el código y pulse **Enter** para agregarlo (admite `3*código` para varias unidades). Al fondo, los **totales** con el botón **COBRAR**. Los botones de función quedan siempre visibles abajo.
- Si un producto no tiene imagen, el mosaico muestra un icono gris; la imagen se le pone desde el panel (ficha del producto).
- **Lista de precios del cliente:** si el cliente elegido tiene una lista distinta de Detalle (por ejemplo Mayorista), los mosaicos muestran el precio de esa lista (los productos sin precio en ella siguen con el de Detalle) y en los datos del cliente aparece el aviso **Precios: MAYORISTA**. Al volver a Consumidor final, regresan los precios de Detalle.

En la tabla **Venta en curso** cada fila muestra el producto (con la etiqueta de precio, la oferta en verde y el descuento en naranja), la cantidad, la unidad, el precio y el total. El **código** va al lado del nombre (en gris) para ahorrar alto, y el **nombre se muestra como mucho en dos líneas**; si es más largo se corta con "…" y el nombre completo aparece al pasar el ratón por encima. La segunda línea (etiqueta de precio, oferta o descuento) solo aparece cuando hay algo que mostrar. La **cantidad** se cambia con el **botón [N]** de la columna Cant. (abre un modal). Al hacer clic en una fila, la selecciona (para aplicarle un descuento). El **último producto agregado aparece arriba** y la numeración (#) baja, así siempre ve lo recién agregado sin desplazarse.

En el panel del **cliente** (arriba a la derecha) se muestra **Factura: FAC-0101-000001**: el número que tomaría la venta si la cobra. Es solo informativo —no se reserva ni se gasta si cancela la venta—; el número se asigna de verdad al **cobrar** (F12), y después ya muestra el siguiente. El **icono de cliente** (figura de persona) junto al nombre abre la ventana para elegir o cambiar el cliente, igual que **F3**.

Cuando la venta tiene muchos artículos, **solo la lista se desplaza** (con su encabezado fijo); el panel del cliente, el campo de código y los totales con el botón **COBRAR** quedan siempre a la vista.

### 5.2 Elegir el cliente y el comprobante (F3)

1. Pulse **F3**.
2. Para un **cliente registrado**: búsquelo por nombre o RNC/cédula y selecciónelo en la lista.
3. Para un cliente **no registrado**: escriba el **RNC o cédula** y el **nombre**; puede marcar **Registrar como cliente nuevo** para guardarlo (con teléfono, correo y dirección).
4. Elija el **comprobante fiscal**: **E32 Consumo**, **E31 Crédito fiscal**, **E44 Regímenes especiales** (exento) o **E45 Gubernamental**. Cada uno indica cuántos e-NCF quedan.
5. Pulse **Aceptar** (o **Consumidor final** si no lleva datos).

**Puntos de fidelidad:** si la empresa tiene activo el programa de puntos, la lista de clientes muestra la columna **Puntos** y, al elegir un cliente registrado, en sus datos aparece el aviso **⭐ 45 puntos = RD$ 450.00** (los puntos que tiene y lo que valen). Si algunos de esos puntos **vencen en los próximos 30 días**, al lado sale en naranja el aviso **⏳ 20 vencen en 30 días**, para recordarle al cliente que los canjee. En el modo clásico los avisos (lista de precios y puntos) van en una fila entre los datos del cliente y el comprobante; en el táctil, en una columna a la derecha. Los puntos ganados en esta caja se suman enseguida, aunque todavía no se hayan enviado al servidor.

### 5.3 Descuento (F4)

1. Pulse **F4**.
2. Elija el alcance: **solo el artículo seleccionado** o **toda la venta**.
3. Elija el tipo: **Porcentaje (%)** o **Monto (RD$)**. En monto escriba los pesos (calculados **sobre el subtotal sin ITBIS**) y debajo verá a qué **porcentaje** equivale; en porcentaje verá a cuántos **pesos** equivale. Escriba **0** para quitar el descuento.
4. Debajo aparece su **tope sin autorización**. Si el descuento (o su equivalente en %) supera ese tope, o el artículo ya tiene oferta, pedirá el **PIN del supervisor** (y el supervisor tampoco puede pasar de su propio tope).
5. Pulse **Aplicar**.

> **Si sube la cantidad de un artículo con descuento autorizado por PIN** (con el botón [N] o volviendo a escanearlo), el descuento se quita y la ventana de descuento se abre sola para pedir **otra vez el PIN** del supervisor: lo autorizó para la cantidad de antes, no para más. Si pulsa *Cancelar*, el artículo queda sin descuento. Bajar la cantidad no lo afecta.

### 5.4 Cobrar (F12)

1. Pulse **F12 · COBRAR**.
2. Agregue una o varias **formas de pago** (se pueden combinar: pago mixto). Aparece un botón por cada forma de pago activa del catálogo del servidor, por ejemplo **+ Efectivo**, **+ Tarjeta Visa/MC**, **+ Tarjeta AMEX**, **+ Transferencia**, **+ Cheque**, **+ Nota de crédito**, **+ Puntos** o **+ Crédito** (este último solo si el cliente registrado lo permite; **+ Puntos** solo con un cliente registrado que tenga puntos y el programa activo).
3. En efectivo escriba lo **recibido** (o pulse **Exacto**). En tarjeta, transferencia o cheque escriba la **aprobación / referencia / número de cheque** (es obligatoria). En **nota de crédito** escriba su **e-NCF** (E34…) o el **número de la devolución** (DEV-0101-000002; si es de esta caja basta el consecutivo) y pulse **Verificar**: el campo se cambia por el e-NCF de la nota, muestra lo que le queda y propone usarlo (sin pasar de lo que falta). Los montos se escriben y se muestran como en el país: coma para los miles y punto para los decimales (1,038.40). Si sobra, el resto queda para otra compra; si no alcanza, complete con otra forma de pago. Una nota de esta caja se puede usar sin conexión; una de otra caja necesita conexión con el servidor. En **puntos** escriba cuántos **puntos a canjear** (la caja propone los que alcanzan para lo que falta, sin pasar de los que tiene): el monto es su valor en pesos. Debajo se ve cuántos tiene el cliente y cuánto vale cada punto. Hay que canjear al menos el **mínimo** que fijó la empresa y no más de los que tiene; funciona sin conexión. Lo pagado con puntos no gana puntos, y el ticket muestra el pago como *Puntos (N puntos)*.
4. Verifique **Pagado**, **Pendiente** y el **Cambio a devolver**. No se puede confirmar si queda pendiente. Con un cliente registrado y el programa de puntos activo, se muestra **Esta venta gana: N puntos** (lo pagado a crédito gana puntos al abonarse; los productos que no acumulan puntos no cuentan). El ticket imprime los **puntos ganados** y el **saldo de puntos** del cliente.
5. Si el cliente **no se lleva todo**, active el switch de **conduce de despacho** e indique el destino (retirar en almacén o enviar), la dirección y el contacto, y cuánto queda pendiente por artículo. Si la mercancía se **envía**, la **dirección** y el **teléfono** son obligatorios. El conduce sale con su propio número de la caja (por ejemplo `CD-0101-000001`) e indica la venta de la que viene. Los **servicios** no aparecen en el conduce (no hay mercancía que entregar); si la venta es solo de servicios, no se ofrece el conduce.
6. Pulse **Confirmar venta** (Enter). Mientras procesa muestra "Cobrando…". La factura se imprime o se guarda en PDF según la configuración de la caja.
7. Al terminar aparece **Venta registrada** con el total y el **cambio a devolver**; pulse **Nueva venta** (Enter) para seguir.

### 5.5 Venta a crédito

En el cobro, use **+ Crédito** (solo si el cliente registrado tiene crédito habilitado). Muestra el disponible y los días. Si el monto supera lo permitido, pide **PIN de supervisor**. El cobro posterior de ese crédito se hace en **Cobros**.

### 5.6 Suspender y recuperar una venta

- **F5 · Suspender:** guarda la venta en curso para atender a otro cliente.
- **F11 · Suspendidas:** abre la lista; pulse **Recuperar** en la que quiera seguir (solo si no hay otra venta en curso) o **Descartar**. Al recuperar se recalculan precios y promociones del momento.

### 5.7 Cotizar (F6) y cargar una cotización (F8)

- **F6 · Cotizar:** crea una cotización con lo que tiene en pantalla y la imprime. No mueve inventario ni usa e-NCF.
- **F8 · Cargar cotización:** búsquela por número o cliente y pulse **Cargar en la venta**. Si venció o cambiaron los precios, elija **usar precio actual** o **precio cotizado**.

Para cancelar toda la venta pulse **F10 · Cancelar venta** (pide confirmación). Ya no hay botón de cancelar en el panel de totales.

---

## 6. Ventas del turno (F9)

**Ventas del turno** muestra las ventas de esta caja en el turno, para reimprimir o enviar por correo.

- Busque por número, cliente, comprobante o forma de pago.
- **Reimprimir:** en la fila, el ícono de **impresora** (sale marcada como **COPIA**, por la térmica o en PDF según la configuración).
- **Correo:** el botón de correo abre el campo para enviar la factura al cliente (necesita conexión).

---

## 7. Cobros (abonos de crédito)

**Cobros** registra los abonos de los clientes a crédito. Entrega un **recibo de ingreso** (no es comprobante fiscal).

1. Busque el cliente por nombre o RNC/cédula y selecciónelo (muestra lo que debe).
2. Escriba el **monto del abono** y elija la **forma de pago** de la lista (las del catálogo; en tarjeta/transferencia/cheque, la **referencia**, obligatoria). El botón **Saldo total** rellena todo lo que debe.
3. Si quiere, marque las **facturas** a las que aplicar el abono (si no, se aplica de la más antigua a la más nueva).
4. Pulse **Registrar abono** (imprime el recibo). Con el programa de puntos activo, el abono gana los puntos de la parte fiada y el recibo muestra los **puntos ganados** y el **saldo de puntos**.

**Reimprimir un recibo:** pulse **Reimprimir recibo** (arriba a la derecha de Cobros). Se abre una ventana:

1. Al abrirla muestra los **recibos recientes de esta caja**. Para buscar uno, escriba parte del **número** (RI-0101-000001), el **cliente** o la **factura** y pulse **Buscar** (o Enter).
2. Pulse el ícono de **imprimir** de la fila: sale una copia marcada **COPIA**, sin abrir la gaveta.
3. Si el recibo es de **otra caja**, escriba su **número completo** (RI-0101-000001): como no está en esta caja, aparece el aviso "se pedirá al servidor" con el botón **Reimprimir**. Necesita conexión con el servidor.

La copia muestra el **saldo pendiente de hoy** del cliente (no el que quedó el día del abono) y no muestra el saldo de puntos. Cada reimpresión queda en la auditoría.

---

## 8. Devoluciones (nota de crédito E34)

**Devoluciones** emite la **nota de crédito (E34)**; la mercancía vuelve al inventario. Pide **PIN de supervisor** salvo que usted tenga el permiso. Para devolver una venta de otra caja hace falta conexión.

1. Busque la venta por su **número de factura completo** (`FAC-0101-000015`) o por su **e-NCF** completo. No se acepta el consecutivo suelto (`15`) ni el número de una nota de crédito (`DEV-...`).
2. En la tabla, escriba cuánto **devolver** por artículo (no más de lo disponible) o pulse **Devolver todo lo disponible**.
3. Elija el **motivo**. No se entrega dinero: la nota de crédito queda como **crédito a favor** del cliente, que la puede usar como forma de pago en otra compra.
4. Escriba el **PIN** si se lo pide y pulse **Registrar devolución** (imprime la nota de crédito).

**Puntos de fidelidad:** si la venta dio puntos al cliente, la devolución le quita la parte devuelta (por ejemplo, si devuelve la mitad, pierde la mitad de los puntos que ganó con esa venta; varias devoluciones nunca quitan más de lo ganado). La nota de crédito imprime los **puntos descontados**. Los puntos que el cliente canjeó para pagar esa venta no se le devuelven: el valor completo queda en la nota de crédito.

**Reimprimir una nota de crédito:** pulse el botón **Reimprimir nota de crédito** (debajo del buscador de la venta). Se abre una ventana:
1. Al abrirse muestra las **devoluciones del turno** de esta caja.
2. Para buscar otra, escriba el número, el e-NCF, la factura o el cliente, **completo o solo una parte** (por ejemplo `DEV-0101-00000` trae todas las que empiezan así), y pulse **Buscar** (o Enter). Busca en todas las notas de esta caja, de cualquier turno.
3. Toque la nota en la lista para ver su **detalle**: la venta, el cliente, el motivo, quién autorizó y cada artículo con la cantidad **vendida**, lo devuelto en **esta nota** y lo **ya devuelto** (la suma de todas las notas de crédito de esa venta, incluida esta), con el subtotal, el ITBIS y el total.
4. Pulse **Reimprimir** (por la térmica o en PDF, según la configuración de la caja). **Volver a la lista** regresa a los resultados.

Una nota de **otra caja** se busca con su número completo (`DEV-0102-000004`) o su e-NCF (`E340000000004`): si no está en esta caja, se pide al servidor (necesita conexión) y se abre directo su detalle.

La nota sale marcada como **COPIA**, con su código de seguridad y su QR, no abre la gaveta y la reimpresión queda registrada.

---

## 9. Cotizaciones

**Cotizaciones** lista las cotizaciones de la caja. (Para crear una, arme la venta y pulse **F6**.)

- **Reimprimir:** vuelve a imprimirla.
- **Facturar:** la carga en la pantalla de Vender para cobrarla.
- **Anular:** con un motivo; luego ya no se puede facturar.

---

## 10. Movimientos de efectivo (F7)

**Movimientos de efectivo** registra entradas y salidas de la gaveta e imprime un comprobante. Puede pedir **PIN de supervisor**.

1. Elija el tipo: **Entrada de efectivo**, **Salida (gasto)**, **Retiro a bóveda** o **Pago a suplidor** (en este último, elija el suplidor).
2. Escriba el **monto** y el **motivo** (por ejemplo "cambio", "transporte", "retiro de mediodía").
3. Pulse **Registrar e imprimir comprobante**. A la derecha ve el historial de movimientos del turno. El efectivo esperado solo aparece si el administrador activó "Mostrar lo esperado al cajero en el cierre"; con el cierre ciego no se muestra.

---

## 11. Cerrar el turno

**Cierre** cierra el turno contando el efectivo. Es un **cierre a ciegas**: normalmente no verá lo esperado; el cuadre lo hace una persona autorizada en el servidor. Si el administrador activó "Mostrar lo esperado al cajero en el cierre", el resumen muestra por cada forma de pago (efectivo, tarjeta, transferencia, cheque) lo contado, lo esperado y la diferencia. El comprobante impreso muestra solo lo contado.

1. Si hay una venta en curso sin cobrar, termínela: el cierre se bloquea mientras exista.
2. **Cuente el efectivo:** active **Por denominación** para contar billetes y monedas uno por uno, o escriba el total en **Efectivo contado**.
3. Escriba lo cobrado en cada **forma de pago** que aparece (cada tarjeta, transferencia y cheque del catálogo por separado; por ejemplo, el total del cierre de lote de cada datáfono).
4. Pulse **Cerrar turno e imprimir conteo** y confirme. Se imprime el conteo y el turno queda **pendiente de cuadre** en el servidor.
5. Si hay una actualización descargada, puede **Reiniciar ahora** para instalarla.

---

## 12. Estado de la caja y sincronización

**Estado** es el panel de diagnóstico. Aquí se gestiona el trabajo **sin conexión**.

- **Tarjetas:** servidor en línea o sin conexión, versión de la caja y del servidor, y el **desfase del reloj** (si Windows está desfasado, avisa).
- **Sincronizar:** el botón **Sincronizar ahora** envía lo pendiente y baja los cambios; muestra cuántas operaciones quedan por enviar y el resultado de la última sincronización.
- **Secuencias e-NCF de esta caja:** cuántos comprobantes quedan de cada tipo y el próximo número. Si se agotan, la caja no puede cobrar ese tipo: avise al administrador.
- **Operaciones rechazadas** y **comprobantes con problemas**: se listan aquí para seguimiento.

**Trabajar sin conexión:** la caja sigue vendiendo aunque el servidor esté apagado; todo se encola y sube cuando vuelve la conexión y usted sincroniza. El contador de "pendientes" de la barra superior le indica cuánto falta por enviar.

---

## 13. Reportes (solo soporte técnico)

**Reportes** muestra reportes con los datos locales de la caja (funciona sin conexión). Elija el reporte, el rango **Desde / Hasta** (o **Hoy** / **Este mes**) y pulse **Ver**, **Excel** o **PDF**.

---

## 14. Configuración de la caja (solo soporte técnico)

**Configuración** ajusta el equipo de esta caja:

- **Impresión:** el **formato de impresión** de esta caja (Térmica 80 mm o No imprimir/guardar PDF), que se usa siempre al cobrar y al reimprimir, la **impresora térmica** y sus **caracteres por línea** (42 para 80 mm), abrir la **gaveta** al cobrar en efectivo y la carpeta de los PDF. Pruebe con **Imprimir prueba** y **Abrir gaveta**.
- **Límites:** tolerancia del cierre y fondo inicial sugerido (algunos llegan fijados desde el servidor).
- **Certificado digital:** elija el certificado instalado en Windows para firmar los e-CF.
- **Respaldos de esta caja:** la caja se respalda al cerrar turno y una vez al día. Puede **Respaldar ahora** y **Restaurar** un respaldo (solo en la misma PC; exige reiniciar y sincronizar antes de volver a vender).
- Pulse **Guardar** al terminar.

---

## Notas finales

- La caja **nunca depende del servidor para vender**: si se cae la red, siga cobrando; sincronice cuando vuelva.
- Si la caja se **restauró de un respaldo**, aparece una franja naranja: **sincronice antes de vender** (hasta entonces no emite comprobantes), para no repetir números.
- Mantenga la **hora de Windows** correcta: un reloj desfasado puede bloquear la emisión de comprobantes.
