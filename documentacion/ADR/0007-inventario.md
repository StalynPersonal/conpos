# ADR 0007 — Inventario por movimientos, costo promedio y concurrencia

**Estado:** aceptada (fase 5)

## Movimientos como fuente de verdad
- Toda variación es un `MovimientoInventario`: inventario inicial, compra, devolución a suplidor, venta,
  devolución de cliente, ajustes (+/−) y transferencias (salida y entrada).
- Los movimientos son **inmutables**: un error se corrige con otro movimiento, nunca editando.
- El Id lo genera el origen (la caja o el servidor). El servidor ignora un movimiento que ya tiene, así
  que reenviar un lote en la sincronización (fase 7) no duplica nada.
- `Existencia` (producto + almacén) es el saldo materializado. Se actualiza en la **misma transacción**
  que el movimiento.

## Costo promedio ponderado
- Las entradas que traen costo (compra, inventario inicial, transferencia recibida) recalculan el promedio:
  `(cantidad × costo + entrada × costo de entrada) / (cantidad + entrada)`, con 4 decimales.
- Las salidas salen al costo promedio vigente, y ese costo queda guardado en el movimiento para los
  márgenes y reportes.
- Si la existencia era 0 o negativa, la siguiente entrada con costo fija el promedio en ese costo.
- Cada movimiento guarda el saldo y el costo resultantes, así el kárdex se lee sin recalcular.

## Existencia negativa
- Se **permite**: una caja sin conexión no debe dejar de vender por un stock desactualizado. El panel
  la marca como alerta para revisarla con un conteo.
- Las transferencias sí exigen existencia suficiente en el origen, porque las hace el administrador
  con datos al día.

## Concurrencia
- `MotorInventario` bloquea la existencia con `SELECT … FOR UPDATE` dentro de la transacción. Si la fila
  no existe, la crea antes con `INSERT … ON CONFLICT DO NOTHING`, así no hay carreras.
- La verificación de duplicado se hace **después** del bloqueo, de modo que dos envíos simultáneos del
  mismo movimiento también quedan en uno.
- Lo comprueba una prueba con 20 ventas simultáneas del mismo producto contra PostgreSQL real: el saldo
  final es exacto y cada venta vio un saldo distinto.

## Auditoría
- Los movimientos y las existencias implementan `INoAuditable`: no generan `RegistroAuditoria`
  (el movimiento ya registra quién, cuándo, qué y por qué). La existencia sí recibe `ChangeVersion`,
  para que las cajas se enteren del nuevo saldo.

## Conteos y transferencias
- Conteo físico: al aplicarlo, la diferencia se calcula contra la existencia **de ese momento**. Si hubo
  ventas mientras se contaba, no se pierden. Cada diferencia se registra como ajuste con su motivo.
- Transferencia: sale del origen al enviarse ("en tránsito") y entra al destino lo recibido, al mismo
  costo. Lo que falta queda como diferencia visible. Anular una transferencia en tránsito devuelve la
  mercancía al origen.

## Caja
- La caja guarda la existencia que le informó el servidor y sus propios movimientos pendientes. Muestra
  una existencia **estimada** (servidor + pendientes), que es aproximada porque otras cajas pueden estar
  vendiendo sin conexión.
- La caja vende del almacén principal de su sucursal, que recibe al registrarse.
