# ADR 0008 — Punto de venta sin conexión: turno, venta, outbox e impresión

**Estado:** aceptada (fase 6)

## Turno
- Una caja tiene a lo sumo **un turno abierto**: se valida en la transacción y además con un índice parcial
  de SQLite (`IX_turnos_abierto ... WHERE "Estado" = 1`).
- Solo vende el cajero que abrió el turno. Otro usuario debe cerrarlo antes; lo puede cerrar un supervisor
  (permiso `caja.autorizar`) si el cajero se fue sin cerrar.
- El fondo inicial queda en el propio turno (no como movimiento aparte).

## Venta
- `Venta` (dominio común) guarda una copia de código, descripción, precio, ITBIS y descuento de cada línea:
  un cambio posterior del catálogo no la altera. Es inmutable; se corrige con una devolución (fase 10).
- Los precios se calculan con `CalculadoraPrecio` (la misma del servidor) y se recalculan al cambiar la
  cantidad, porque el escalón por volumen puede cambiar.
- Descuento por línea o a toda la venta. El ITBIS se desglosa sobre el total ya descontado.
- Pagos mixtos: varios pagos, incluso del mismo método (dos tarjetas). Solo el efectivo da cambio: los
  pagos sin efectivo no pueden superar el total. El crédito queda para la fase 10.
- Comprobante: E32 por defecto; E31 y E45 exigen RNC (9 dígitos) o cédula (11). El e-NCF se asigna en la
  fase 8; hasta entonces la venta lleva el número consecutivo de la caja (`C2-000045`).

## Una transacción por operación + outbox
- `PosLocal.GuardarVentaAsync` guarda en **una sola transacción**: el siguiente número de venta, la venta
  con líneas y pagos, una salida de inventario por línea y la operación pendiente para el servidor.
- El Id del movimiento de inventario es el de la línea de venta: si la sincronización lo reenvía, el
  servidor no lo duplica (ADR 0007).
- `operaciones_pendientes` (outbox) tiene un **consecutivo por caja** sin huecos (`Secuencia`), para que el
  servidor detecte operaciones faltantes. Tipos: `TurnoAbierto`, `Venta`, `MovimientoCaja`, `TurnoCerrado`.
  Se guarda la referencia (tipo + Id); el contenido se arma al enviar (fase 7), lo que es seguro porque
  esos registros son inmutables.
- Las escrituras se serializan en el proceso (una caja = un proceso) y el índice único
  `(TerminalId, Numero)` es la segunda defensa contra números repetidos.

## Autorización con PIN de supervisor
- Requieren PIN: descuentos de usuarios sin permiso de descuento o por encima del máximo configurado,
  movimientos de efectivo de usuarios sin permiso, y cierres con diferencia mayor que la tolerancia
  (además de un motivo).
- El PIN se valida sin conexión contra los hashes PBKDF2 de los supervisores (`caja.autorizar`).
- Tras 5 PIN incorrectos seguidos se bloquea 1 minuto. Todo intento queda en la auditoría local.

## Cuadre
- Efectivo esperado = fondo + ventas en efectivo (neto del cambio) + entradas − salidas − retiros.
  Abonos y reembolsos se suman con la fase 10.
- Conteo por denominación (billetes y monedas de RD$) o un total sin detalle.
- No se permite retirar más efectivo del esperado.

## Impresión
- Configurable por caja: **térmica 77 mm**, **carta 8½ × 11** o **no imprimir (PDF)**; el cajero puede
  cambiarlo al cobrar.
- Térmica: el texto se arma en `FormateadorTicket` (ancho fijo, 42 columnas por defecto, configurable) y
  se codifica a **ESC/POS** con la página de códigos PC850 (tildes y ñ). Se envía en RAW por la cola de
  Windows (winspool), así sirve cualquier impresora con driver instalado (USB, red o serie). La gaveta se
  abre con el pulso `ESC p` por la impresora térmica.
- Carta y PDF: se dibujan con **GDI+** (`PrintDocument`), sin librerías externas. El PDF es la misma
  página enviada a "Microsoft Print to PDF" (incluida en Windows 10 y 11), así carta y PDF salen iguales.
- Un error de impresión **nunca deshace la venta**: se informa y se reimprime desde "Ventas del turno".
  Las reimpresiones salen marcadas como COPIA y quedan en la auditoría.
- El código QR y el código de seguridad del e-CF se agregan en la fase 9.

## Teclado
- El WebView tiene desactivadas las teclas del navegador (`AreBrowserAcceleratorKeysEnabled = false`):
  F5 no recarga (no se pierde la venta en curso) y F2–F12 llegan al punto de venta (F12 = Cobrar).
