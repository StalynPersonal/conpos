# ADR 0013 — Compras y recepción, cuentas por pagar y gastos

**Estado:** aceptada (fase 11)

## Alcance
- Flujos 3.16 (compras y recepción), 3.19 (cuentas por pagar) y 3.20 (gastos).
- Todo vive en el servidor y se administra desde el panel (`/admin/suplidores`, `/admin/compras`, `/admin/finanzas`).
- Nada de esto se replica a las cajas. La única entrada desde la caja es la salida de efectivo (ver Gastos).

## Suplidores
- Tienen nombre, RNC o cédula (no se repite), contacto, plazo de crédito en días y la marca **informal**.
- Un suplidor informal es una persona física que no da comprobantes. Necesita cédula o RNC porque la empresa le emite el E41.
- El saldo por pagar se calcula con sus cuentas pendientes; no se guarda en el suplidor.

## Órdenes de compra
- Número consecutivo `OC-000001`, suplidor, almacén, líneas con cantidad y costo esperado sin ITBIS.
- Estados: Pendiente → Parcial → Recibida, o Cancelada (solo sin recepciones).
- Cada recepción suma a la cantidad `Recibida` de la línea.

## Recepción (flujo 3.16)
- Puede ir contra una orden (total o parcial) o sin orden.
- **Diferencias contra la orden:** si llega más de lo pendiente, a otro costo o un producto fuera de la orden, se rechaza.
  Para registrarla hay que marcar la autorización con un motivo; queda guardado quién autorizó (usuario del panel).
- **Costo:** se registra por unidad base y **sin ITBIS**. El ITBIS de compra es crédito fiscal y no forma parte del costo.
- **Inventario:** cada línea es un movimiento `Compra` con costo por el `MotorInventario`, que recalcula el costo
  promedio ponderado. Todo ocurre en una sola transacción: recepción, inventario, orden, E41 y cuenta por pagar.
- **Comprobante:**
  - `DelSuplidor`: NCF (`B` + 10 dígitos) o e-NCF (`E` + 12 dígitos) del suplidor, normalizado sin guiones.
  - `CompraE41`: solo para suplidores informales (ver abajo).
  - `Ninguno`: se permite, pero no entra al 606.
- **Tipo de bien o servicio del 606** (1 a 11): se elige en cada recepción; por defecto 9, costo de venta. *Verificar
  la tabla vigente de la DGII.*
- **Crédito:** crea la cuenta por pagar por el monto a pagar. El vencimiento es el indicado o la fecha + plazo del suplidor.

## Comprobante de compras E41
- Lo emite **el servidor**, firmado con su certificado (la configuración fiscal del panel). Las cajas no participan.
- El e-NCF se toma **directamente del pool** del tipo 41, con bloqueo de fila (`FOR UPDATE`), dentro de la
  transacción de la recepción. No hay asignación por caja. Sin rango vigente se rechaza con un mensaje para registrarlo.
- Emisor = la empresa; Comprador = el suplidor informal (su cédula o RNC).
- `IndicadorMontoGravado` 0 (precios sin ITBIS).
- **Retenciones:** se retiene el 100 % del ITBIS y el ISR del **tipo de retención (606)** y porcentaje elegidos,
  redondeados por línea. El monto a pagar = total − ITBIS retenido − ISR retenido. El tipo y el porcentaje se proponen
  desde la **ficha del suplidor informal** (por defecto 2 · Honorarios al 15 %) y se pueden cambiar en la recepción.
  Opciones: 1 Alquileres 15 %, 2 Honorarios 15 %, 2 Servicios técnicos 3 %, 3 Otras rentas 15 %, 4 Rentas presuntas
  3 % o sin retención (tabla "Retenciones ISR-ITBIS" de la DGII, revisada el 16/12/2026). El 606 usa el tipo guardado;
  las recepciones anteriores con ISR quedaron con el tipo 3.
- Queda como `ComprobanteFiscal` con `TerminalId` nulo, en estado `PendienteEnvio`. El mismo trabajador de
  envío de la fase 9 lo manda a la DGII. En el panel de facturación aparece como "Servidor".

## Cuentas por pagar (flujo 3.19)
- Origen: compra o gasto a crédito. Una sola cuenta por documento de origen.
- **Pago a suplidor** (`PS-000001`): efectivo, transferencia, cheque o tarjeta. Si no es efectivo, la referencia es
  obligatoria. Se aplica a las facturas del suplidor **de la más antigua a la más nueva**. No se permite pagar más de lo
  que se debe (no hay saldo a favor de suplidores).
- Resumen: total por pagar, vencido, lo que vence en 7 días, facturas pendientes y pagos recientes.
- No se registra como movimiento de caja: los pagos a suplidores se hacen desde la administración. Si un pago sale
  de la caja, el cajero lo registra como salida de efectivo y se clasifica como gasto.

## Gastos (flujo 3.20)
- **Categorías** con su tipo de bien o servicio del 606. Se siembran 10 de fábrica (energía eléctrica, agua,
  teléfono, alquiler, transporte, compras menores, mantenimiento, nómina, gastos bancarios, otros).
- **Gasto del panel:** categoría, descripción, proveedor, comprobante, subtotal + ITBIS y forma de pago.
  - A crédito exige el suplidor y crea la cuenta por pagar.
  - **E43 (gastos menores):** lo emite el servidor igual que el E41, con un único ítem de servicio exento.
    No admite ITBIS.
- **Salida de efectivo de una caja:** al sincronizarse, el servidor crea un gasto **por clasificar** con el monto, el
  motivo y la caja. En Finanzas se le pone categoría, proveedor y comprobante; subtotal + ITBIS debe dar lo que salió.
  Un gasto con E43 emitido ya no se reclasifica.
- Resumen por período y por categoría; los pendientes de clasificar se muestran siempre.

## Consecutivos
- Números por tabla (`max + 1`), considerando también lo agregado y aún no guardado (varias salidas de caja en un mismo
  lote). Un índice único evita duplicados si dos usuarios guardan a la vez.

## Pendiente / verificar
- ~~Tabla vigente de tipos de bienes y servicios del 606 y los porcentajes de retención a informales.~~ Revisada el
  16/12/2026: la tabla 1–11 coincide; la retención de ISR ahora se elige por tipo (ver "Retenciones").
- Reporte 606 (formato TXT de la DGII): fase 12, con los datos que ya quedan guardados (NCF, tipo, ITBIS, retenciones).
- Notas de crédito/débito de suplidores y devoluciones de compra.
- Pago a suplidores desde la caja como operación propia (hoy se registra como salida de efectivo).
