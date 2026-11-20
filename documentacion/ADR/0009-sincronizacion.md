# ADR 0009 — Sincronización caja ↔ servidor

**Estado:** aceptada (fase 7)

## Principios
- Siempre la **inicia la caja** (HTTP en la LAN, con el token JWT de la caja). El servidor nunca llama a la caja.
- La venta **nunca depende** del servidor: la sincronización corre en segundo plano, de a una por vez.
- Cada ciclo: verificar servidor y versión mínima → **subir** el outbox → **bajar** cambios → **latido**.
- Si la caja tiene una versión menor que la mínima exigida, la sincronización se detiene (la caja sigue vendiendo).
- Periodicidad configurable (`Caja:IntervaloSincronizacionSegundos`, 60 s). Si falla, la espera se duplica
  hasta 5 minutos. El cajero puede sincronizar a mano desde la barra superior o desde Estado.

## Subida (outbox → inbox)
- La caja envía lotes de 50 operaciones en orden de su consecutivo (`Secuencia`), con los datos completos
  (venta con líneas y pagos, turno, movimiento de caja).
- El servidor procesa **cada operación en su propia transacción** y la registra en `operaciones_recibidas`
  con el Id que generó la caja. Si llega otra vez, responde `YaRecibida` sin tocar nada (idempotente).
- La caja marca como enviada **solo lo confirmado**. Al confirmarse una venta, sus salidas de inventario
  locales pasan a "sincronizadas".
- La venta se reconstruye en el servidor con las mismas reglas del dominio y **el total debe coincidir**
  con el de la caja. La salida de inventario usa el Id de la línea (ADR 0007) y sale al costo promedio.
- Una operación que viola una regla (total distinto, turno inexistente, producto desconocido...) queda
  **Rechazada**: se registra con el motivo, no frena las siguientes y no se reintenta. Se ve en el panel
  (Cajas y sincronización) y en la pantalla Estado de la caja.
- Un consecutivo salteado marca la caja con "Faltan operaciones".
- El cierre de turno se registra tal como lo hizo la caja (la caja ya validó tolerancia y supervisor).

## Bajada (cursor por entidad)
- Entidades, en orden de dependencia: unidades, categorías, marcas, listas de precio, productos,
  presentaciones, precios, roles, usuarios y existencias del almacén de la caja.
- `GET /api/sincronizacion/cambios/{entidad}?desde=N&limite=M` devuelve lo que tiene `ChangeVersion > N`,
  en orden, de a 500, con `HayMas`. La caja aplica cada página en una transacción y adelanta el cursor.
- Los borrados llegan como `Eliminado = true` (la caja deja de venderlos). La caja hace alta o
  actualización por Id: nunca borra.
- Un usuario desactivado o eliminado en el servidor **pierde la sesión** en la caja al sincronizar.

## Orden de versiones (no perder cambios)
- Riesgo: una transacción toma la versión 10, otra toma la 11 y confirma primero; una caja lee 11, adelanta
  su cursor y nunca ve la 10.
- Solución: el interceptor toma un **candado transaccional global** (`pg_advisory_xact_lock`) antes de la
  primera versión y lo mantiene hasta el COMMIT (si no hay transacción, abre una). Las versiones se
  confirman en el mismo orden en que se asignan. La recepción de operaciones toma el mismo candado.
- Costo: las escrituras de entidades sincronizables se serializan por unos milisegundos; para el volumen
  de una ferretería es despreciable. Lo verifica una prueba que demuestra que la segunda escritura espera.

## Latido
- Versión de la caja, operaciones pendientes, hora de la caja (desfase del reloj) y espacio libre en disco.
  Se muestran en "Cajas y sincronización" con alertas (sin sincronizar hace más de 15 min, reloj desfasado
  más de 5 min, rechazadas, faltan operaciones). Estos campos no generan registros de auditoría.

## Fechas
- PostgreSQL (Npgsql) solo acepta `DateTimeOffset` en UTC: el servidor normaliza a UTC todo lo que llega
  de las cajas.
