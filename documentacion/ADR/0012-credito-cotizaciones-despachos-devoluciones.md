# ADR 0012 — Crédito y cuentas por cobrar, cotizaciones, despachos y devoluciones

**Estado:** aceptada (fase 10)

## Clientes
- Se administran en el servidor y se replican a las cajas como el catálogo: ChangeVersion y cursor, con la entidad `clientes`.
- Cada cliente tiene:
  - Comprobante propuesto: E31, E32 o E45.
  - Lista de precios propia, opcional.
  - Crédito: habilitado, límite y plazo en días.
- El RNC o la cédula no se repite.
- El **saldo** y el **saldo a favor** los recalcula el servidor con las cuentas por cobrar y llegan a las cajas.
- Corrección en el servidor: lo que no se audita (saldos, datos del latido) igual sube la versión de sincronización. Antes, un cambio solo de saldo no llegaba a las cajas; lo detectó la prueba de integración.
- Pendiente: alta de clientes desde la caja sin conexión, con deduplicación por RNC o cédula.

## Venta a crédito (flujo 3.8)
- **Datos de la venta:**
  - El método de pago `Credito` exige un cliente registrado y puede combinarse con otros métodos.
  - La venta guarda `ClienteId`, `MontoCredito` y `FechaLimitePago` (fecha + días de crédito).
  - En el e-CF lleva `TipoPago` 2, `FechaLimitePago` y forma de pago 4.
- **Saldo conocido en la caja:** saldo del servidor + ventas a crédito de la caja que el servidor aún no convirtió en cuenta − abonos y rebajas por devolución que todavía no se enviaron.
- **Necesita PIN de supervisor** (queda auditado) si:
  - El usuario no tiene el permiso de vender a crédito.
  - El cliente no tiene crédito habilitado.
  - Supera el límite.
  - Supera el tope sin conexión (parámetro de la caja, RD$20,000 por defecto).
- **En el servidor:** la venta crea la `CuentaPorCobrar`, con el Id de la venta y replicada a las cajas. Si el cliente tiene saldo a favor, se descuenta de esa cuenta.

## Abonos (flujo 3.18)
- Se cobran en cualquier caja, sin conexión, y se imprime un **recibo de ingreso** (no es e-CF).
- La caja aplica el abono a las facturas más antiguas, incluidas sus ventas a crédito todavía sin sincronizar.
- **El servidor aplica con los saldos reales:**
  1. Primero a lo que propuso la caja.
  2. Lo que sobre, a las demás facturas del cliente, de la más antigua a la más nueva.
  3. Lo que todavía sobre queda como **saldo a favor**. Esto cubre el caso de dos cajas que cobran la misma factura sin conexión.
- Los abonos en efectivo suman al efectivo esperado del cierre.

## Cotizaciones (flujo 3.6)
- Se crean desde la venta en curso (F6). No mueven inventario ni usan e-NCF. Vigencia configurable: 15 días por defecto.
- Se cargan en el POS (F8):
  - Las de la propia caja, sin conexión.
  - Las de otra caja, con su número completo, consultando al servidor.
- Si venció, se recotiza con los precios de hoy. Si no venció y los precios cambiaron, el cajero elige entre el precio cotizado (la línea queda con precio fijo) y el actual.
- Al cobrar, la venta lleva `CotizacionId` y la cotización queda **facturada**, en la caja y en el servidor.

## Despachos / conduces (flujo 3.15)
- Al cobrar se puede indicar qué parte no se lleva el cliente.
  - Destino: almacén, domicilio u obra, con dirección y contacto.
  - Se guarda el conduce con la venta, como operación aparte, y se imprime.
- El inventario sale al facturar. El conduce solo controla lo pendiente de entregar.
- El almacén registra las entregas en el panel (**Despachos**), totales o parciales. No se entrega más de lo pendiente. Estados: abierto, parcial y cerrado.

## Devoluciones (flujo 3.11)
- Se busca la venta por su número (de esta caja) o por su e-NCF.
  - Si no es de esta caja, se consulta al servidor, que devuelve la venta y lo ya devuelto en todas las cajas.
  - **Sin servidor no se permite.**
- No se puede devolver más de lo vendido menos lo ya devuelto. El último resto de una línea se devuelve por su saldo exacto, sin diferencias de centavos.
- **Requisitos:** PIN de supervisor y motivo.
- **Lo que pasa al registrarla:**
  - Se emite una nota de crédito **E34**, con el e-NCF tomado en la misma transacción. En el e-CF:
    - `InformacionReferencia` lleva el e-NCF original y su fecha.
    - Código de modificación: 1 si se devolvió todo, 3 si es parcial.
    - `IndicadorNotaCredito` vale 1 si pasaron más de 30 días.
  - La mercancía vuelve al inventario.
- **Formas de reembolso:**
  - Efectivo: sale de la caja y resta del cuadre.
  - Mismo medio de pago.
  - Rebaja de la cuenta por cobrar, solo si la venta fue a crédito. Lo que exceda la deuda queda como saldo a favor.
- E34 queda habilitado de fábrica en la asignación de secuencias. La nota de crédito se firma y se envía a la DGII con el mismo flujo de los demás comprobantes (ADR 0011).

## Pendiente
- Clientes creados en la caja sin conexión, con deduplicación.
- Abonos aplicados a facturas elegidas por el cajero (hoy, a las más antiguas).
- Anular cotizaciones.
- Notas de débito (E33).
