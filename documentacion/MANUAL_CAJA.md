# ConPOS — Manual de la caja (para el cajero)

Esta es la guía para usar el **punto de venta** de ConPOS: la pantalla donde se
vende todos los días. La caja funciona **aunque no haya conexión** con el
servidor: puede vender sin internet y lo pendiente se envía solo cuando el
servidor vuelve.

> Lo que ve y puede hacer depende de su **rol** (Cajero, Supervisor, Soporte).
> Si una opción no le aparece, su usuario no tiene ese permiso.

---

## 1. Entrar a la caja

1. Abra ConPOS en la computadora de la caja.
2. Escriba su **usuario** y **contraseña** y pulse Entrar.

Si es la primera vez que se usa esa computadora, aparecerá la pantalla
**"Registrar esta caja"**: eso lo hace el técnico de soporte una sola vez (ver
el manual del servidor). Usted solo necesita su usuario y contraseña.

### La barra de arriba
Siempre muestra:
- La **caja** y el **turno** abierto (número, fecha y hora de apertura).
- **Pendientes:** cuántas operaciones faltan por enviar al servidor.
- El estado del **servidor**: conectado o **"Sin conexión"**.
- El botón para **sincronizar** (a la derecha). Púlselo para enviar lo
  pendiente y recibir cambios (productos, precios, clientes, nuevos e-NCF).

### El menú de la izquierda
Son íconos; al pasar el ratón (o con el botón ☰) muestran los nombres:
**Vender, Ventas del turno, Cobros, Devoluciones, Cotizaciones, Movimientos de
efectivo, Cierre** y, abajo, **Estado**. Las opciones **Reportes** y
**Configuración** solo las ve el usuario de **soporte técnico**.

---

## 2. Atajos de teclado (pantalla Vender)

| Tecla | Para qué |
|---|---|
| **F2** | Buscar un producto por descripción |
| **F3** | Elegir el cliente y el tipo de comprobante |
| **F4** | Aplicar un descuento |
| **F5** | Suspender la venta actual (dejarla en pausa) |
| **F6** | Crear una cotización |
| **F7** | Movimientos de efectivo (entradas, salidas, retiros, pagos) |
| **F8** | Cargar una cotización guardada |
| **F9** | Ver las ventas del turno / reimprimir |
| **F10** | Cerrar el turno |
| **F11** | Ver las ventas suspendidas |
| **F12** | Cobrar |

Los mismos atajos están en la barra de abajo de la pantalla Vender: un clic en
"F2 Buscar", "F12 Cobrar", etc., hace lo mismo que la tecla.

---

## 3. Abrir el turno

Al entrar, si no tiene un turno abierto, la caja le pide el **fondo inicial**
(el efectivo con que empieza la gaveta). Escríbalo y confirme.

- El número de turno es correlativo por caja (el primero es **#1**).
- Mientras el turno esté abierto puede vender, cobrar y registrar movimientos.

---

## 4. Hacer una venta

### 4.1 Agregar productos
En el campo **"Código o código de barras"**:
- Escriba (o **escanee**) el código y pulse **Enter**: la línea se agrega con la
  cantidad del campo "Cantidad" (1 si no la cambia).
- Para otra cantidad, escriba la cantidad, un asterisco y el código:
  `2*MAR-16` agrega 2 unidades; `3.5*CLV-3` agrega 3.5 libras.
- Ese campo **solo acepta códigos exactos**. Si escribe una descripción (por
  ejemplo "cable"), avisa que no existe ese código y le recuerda usar **F2**.

**Buscar por descripción (F2):** abre la ventana "Buscar producto". Escriba el
código o palabras de la descripción en cualquier orden ("cable 12" encuentra
"Cable THHN #12"). Use ↑ y ↓ para moverse, **Enter** o doble clic para elegir y
**Esc** para cerrar sin elegir. No importan mayúsculas ni tildes.

**Unidad:** cuando un producto se vende en varias presentaciones (por ejemplo
metro y rollo), al elegirlo puede escoger la **unidad**. Si tiene una sola
unidad, se muestra fija. La unidad de una línea ya agregada no se cambia:
quítela con su papelera y agréguela de nuevo.

Para **quitar** una línea, use su **papelera**.

### 4.2 Elegir el cliente (F3)
- **F3** abre el diálogo del cliente: a la izquierda busca y elige un cliente
  registrado; a la derecha se ve el **tipo de comprobante** (E31 crédito fiscal,
  E32 consumo, E44 régimen especial, E45 gobierno).
- Si no elige un cliente registrado, puede escribir el **RNC/cédula y nombre** y
  marcar **"Registrar como cliente nuevo"**.
- Si no elige cliente, la venta sale como **consumidor final (E32)**.

### 4.3 Descuentos (F4)
- **F4** aplica un descuento (porcentaje o monto) a la línea seleccionada o a la
  venta.
- **Todo descuento pide el PIN de un supervisor**, salvo que quien venda sea
  supervisor (descuenta hasta su propio tope sin PIN).
- Si el artículo ya tiene una **oferta/promoción**, aplicarle además un descuento
  manual también pide PIN.

### 4.4 Cobrar (F12)
1. Pulse **F12**. En "Formas de pago" **no viene nada predeterminado**.
2. Pulse la forma de pago (**+ Efectivo**, Tarjeta, Transferencia, Crédito…).
   Se propone el total; puede cambiarlo. Se admite **pago mixto** (varias formas
   en la misma venta). En efectivo puede usar **"Exacto"** o escribir lo
   recibido para ver el cambio.
3. Pulse **"Confirmar venta"** (o Enter).
   - El botón cambia a **"Cobrando…"** con un indicador girando y el resto de la
     pantalla se bloquea mientras procesa, para que no quede dudando si pulsó.

Al terminar, la venta queda con su **número interno** (por ejemplo
`FAC-0101-000001`) y su **e-NCF fiscal** (por ejemplo `E320000000001`). Son
distintos: el número interno es para usted, el e-NCF es el comprobante fiscal.

La factura/ticket se imprime según el formato configurado (térmico, carta/PDF o
no imprimir). Lleva un **código de barras** con el número interno para
localizar la venta con el lector (por ejemplo al hacer una devolución).

### 4.5 Venta a crédito
- En el cobro, elija **"+ Crédito"**. El cliente es obligatorio y debe tener el
  crédito habilitado.
- La caja muestra el **crédito disponible**. Si la venta lo supera, pide el PIN
  de un supervisor.

### 4.6 Conduce de despacho (el cliente no se lleva todo)
Al cobrar, marque **"El cliente no se lleva todo: generar conduce de despacho"**,
indique cuánto queda **pendiente de entregar** y el destino (retira en tienda,
envío a domicilio u obra). Se genera un **conduce** (`CD-...`) para controlar la
entrega. Las entregas se registran luego en el panel.

---

## 5. Cotizaciones

- **Crear (F6):** arme la venta como siempre y pulse **F6**. Se genera una
  cotización (`COT-...`) con vigencia (por ejemplo 15 días). No mueve inventario
  ni usa e-NCF.
- **Cargar (F8):** abre el buscador de cotizaciones de la caja. Elija una y pulse
  **"Cargar en la venta"**; luego cobre como una venta normal. Al facturarla,
  queda marcada **"Facturada"**.
- **Anular:** en el menú **Cotizaciones**, botón "Anular" + motivo. Una
  cotización **facturada no se puede anular**.

---

## 6. Devoluciones (nota de crédito E34)

1. Menú **Devoluciones** > busque la venta (por su número, el número corto o
   escaneando el código de barras del ticket).
2. Elija los artículos y cantidades a devolver (no más de lo vendido).
3. Elija el **motivo** y la forma de **reembolso** (efectivo, saldo a favor o
   rebaja de la cuenta por cobrar).
4. Si su rol no tiene el permiso "Hacer devoluciones", la caja pide el **PIN de
   un supervisor**.

Se genera una **nota de crédito** (`DEV-...`) con su e-NCF **E34** que referencia
la factura original, y la mercancía **vuelve al inventario**.

> Para devolver una venta que **no está en esta caja**, se consulta al servidor.
> Sin conexión con el servidor no se puede.

---

## 7. Cobros y abonos (crédito)

Menú **Cobros**:
1. Busque el cliente. Verá sus facturas pendientes con su saldo.
2. Escriba el monto del abono (puede **marcar** facturas específicas; si no
   marca, el abono va a la más antigua).
3. Elija la forma de pago y **Registrar abono**.

Se imprime un **recibo de ingreso** (`RI-...`). El recibo **no es un comprobante
fiscal**.

---

## 8. Movimientos de efectivo (F7)

Menú **Movimientos de efectivo** (o **F7**):
- **Entrada** de efectivo (por ejemplo, cambio).
- **Salida (gasto)** — llega al panel como un gasto "por clasificar".
- **Retiro a bóveda**.
- **Pago a suplidor** — rebaja la cuenta por pagar de ese suplidor.

Algunos movimientos piden el **PIN de un supervisor**. Cada uno imprime su
comprobante interno.

---

## 9. Suspender y recuperar una venta

- **F5 (Suspender):** guarda la venta en pausa y limpia la pantalla para atender
  a otro cliente. Aparece el contador "Suspendidas".
- **F11:** muestra las ventas suspendidas; elija **Recuperar** para seguir con
  ella.

Las suspendidas son solo de esta caja, no mueven inventario ni usan e-NCF. Al
recuperarlas se recalculan con los **precios del momento**.

---

## 10. Ventas del turno y reimpresión (F9)

**F9** abre la lista de ventas del turno (con buscador y paginación). Desde ahí
puede **reimprimir** una venta (sale marcada **"*** COPIA ***"**) o **enviarla
por correo** (si el correo está configurado en el panel).

---

## 11. Cerrar el turno (F10)

El cierre es un **conteo ciego**: usted cuenta el efectivo y anota lo recibido
por tarjeta, transferencia y cheque, pero la caja **no le muestra lo esperado ni
la diferencia** (eso evita "cuadrar a mano"). El cuadre real lo hace una persona
autorizada en el panel.

1. Pulse **F10**.
2. Cuente el **efectivo** (por denominación o un total) y anote las otras formas
   de pago.
3. **"Cerrar turno e imprimir conteo"** y confirme.

Se imprime (o guarda en PDF) un **comprobante de conteo preliminar** con lo
contado por forma de pago, sin esperado ni diferencia, y queda **"pendiente de
cuadre"**. Puede abrir otro turno sin esperar el cuadre.

> **Sincronice** después de cerrar, para que el cierre suba al servidor.

> Su administrador puede activar en el panel el modo **no ciego**: entonces la
> pantalla sí muestra el efectivo esperado y la diferencia al cerrar.

---

## 12. Trabajar sin conexión

- Si el servidor se apaga, arriba aparece **"Sin conexión"**. **Puede seguir
  vendiendo**; el contador "Pendientes" sube.
- Cuando el servidor vuelva, pulse **sincronizar**: lo pendiente se envía y
  "Pendientes" vuelve a 0. Nada se duplica.

Qué **no** se puede hacer sin servidor: devolver una venta que no está en esta
caja, y enviar facturas por correo.

---

## 13. Estado de la caja

Menú **Estado** muestra:
- Si el servidor está disponible, las versiones y el **desfase del reloj**.
- **Operaciones pendientes de enviar**.
- Los **e-NCF disponibles** de cada tipo, con el próximo número.
- Los comprobantes electrónicos de la caja.

Si la caja se queda con pocos e-NCF de un tipo, al sincronizar pide
automáticamente un **bloque nuevo** al servidor.

---

## 14. Promociones y kits (cómo se ven al vender)

- **Promociones:** se aplican **solas**, también sin conexión. No se acumulan: a
  cada artículo le toca la que más le conviene al cliente. En la línea aparece
  "Oferta: …" y en los totales "Usted ahorra RD$ …".
- **Kits (combos):** se venden con su propio código; al venderlos se descuentan
  del inventario **sus componentes**, no el kit.

---

## 15. Mensajes frecuentes

| Mensaje | Qué significa / qué hacer |
|---|---|
| **"Sin conexión"** | El servidor no responde. Puede seguir vendiendo; sincronice cuando vuelva. |
| **"No hay e-NCF disponibles"** de un tipo | Ese tipo de comprobante se agotó. Sincronice; si sigue, avise al administrador para que registre un rango nuevo. |
| **"No hay existencia suficiente…"** | El producto no tiene stock y el negocio no permite vender en negativo. Avise al encargado. |
| Pide **PIN de supervisor** | La operación (descuento, devolución, movimiento) necesita autorización. Un supervisor escribe su PIN. |
| **"El reloj de esta caja está … adelantado/atrasado…"** | El reloj de la computadora está desfasado. No se emiten comprobantes hasta corregirlo. Avise a soporte. |
| **"*** COPIA ***"** en un ticket | Es una reimpresión; el original ya se entregó. |

---

## 16. Recomendaciones diarias

- **Sincronice** al empezar el día, después de cerrar el turno y cada vez que
  vuelva la conexión.
- Revise el contador **"Pendientes"**: si no baja a 0, avise a soporte.
- Cuente bien el efectivo al **cerrar** (el cuadre se revisa en el panel).
- Si algo no coincide con lo que dice este manual, anótelo y avise al
  administrador o a soporte.
