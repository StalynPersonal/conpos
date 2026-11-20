# ADR 0015 — Pruebas de integración, concurrencia y rendimiento

**Estado:** aceptada (fase 13)

## Qué se prueba de punta a punta
Cajas reales (SQLite, con todos sus servicios) contra el servidor real (ASP.NET Core en memoria con PostgreSQL), por HTTP.
Un ayudante común (`EntornoIntegracion`) crea productos, registra cajas y les da una **red interrumpible**:
- `Caido`: el servidor o la red no responde.
- `PerderRespuestaDelEnvio`: el servidor procesa el lote pero la respuesta no llega (corte a mitad de la sincronización).

Escenarios:
1. **Cuatro cajas sin conexión venden el mismo producto** (10 en existencia, 16 vendidas) y sincronizan **a la vez**.
   Se comprueba:
   - El inventario central queda en −6 (se permite vender en negativo y sale en "existencias negativas").
   - El kardex tiene las 12 ventas al costo promedio.
   - Cada venta llegó una vez, con un e-NCF distinto y dentro del bloque de su caja.
   - Cada caja recibe la existencia real.
   - Los reportes consolidados ven las 4 cajas sin avisos.
2. **Tres cajas sin conexión venden a crédito y cobran abonos al mismo cliente**, y sincronizan a la vez: el saldo
   consolidado y el de cada cuenta cuadran, y vuelven a las cajas.
3. **Respuesta perdida**: el reintento no duplica ventas, movimientos ni operaciones recibidas.
4. **Muchas ventas sin conexión** (60): se envían en lotes de 50, con operaciones y e-NCF consecutivos, sin huecos.
5. **Caja perdida sin respaldo** (escenario E del flujo 3.23), con una licencia de una sola caja:
   - La reinstalada no entra mientras la vieja siga activa.
   - Al dar de baja la vieja, su bloque se congela y se concilia: 2 usadas y el resto libre. Los libres se anulan con
     ANECF ante la DGII.
   - La caja vieja ya no sincroniza; su venta pendiente queda perdida.
   - La reinstalada entra con UUID nuevo, un bloque que no se cruza con el viejo y vende normalmente.

## Defecto encontrado y corregido: actualizaciones perdidas del inventario
- **Síntoma:** con las cuatro cajas sincronizando a la vez, todas respondían "Exitosa" pero la existencia central quedaba
  en −2 en vez de −6.
- **Causa:**
  - El servidor procesa el lote de una caja con un solo contexto de EF y una transacción por operación. Cada operación
    toma el bloqueo global, así que las cajas se turnan.
  - Pero la existencia quedaba en memoria (seguimiento de cambios) de la operación anterior del mismo lote. El
    repositorio la devolvía sin volver a bloquearla ni releerla.
  - Si otra caja la había movido en medio, se pisaba su actualización.
- **Corrección (dos capas):**
  1. `SincronizacionService` descarta lo que queda en memoria después de cada operación (ya estaba guardado). Así cada
     operación lee datos frescos: existencias, cuentas, saldos.
  2. `InventarioRepository.ObtenerParaActualizarAsync`:
     - Si la existencia está en memoria sin cambios pendientes, la vuelve a bloquear (`FOR UPDATE`) y la relee.
     - Solo reutiliza la de memoria si tiene cambios de esta misma transacción.
- **Pruebas:**
  - Una prueba determinista del servidor reproduce la intercalación: lote de A, venta de B en medio, siguiente venta de A.
  - Sin la corrección, esa prueba da 7 en vez de 4 y la de cuatro cajas da 2 en vez de −6.
  - El escenario de crédito pasa también sin la capa 1, porque los saldos de cliente se recalculan sumando las cuentas
    en la base. Se mantiene como cobertura y la capa 1 como defensa general.

## Rendimiento (requisitos no funcionales del plan)
Medido en una caja real con **50,000 productos**. Se toma la mediana de 5 corridas tras una de calentamiento, y quedó como
prueba con el rasgo `Categoria=Rendimiento`.

| Operación | Antes | Después | Límite |
|---|---|---|---|
| Búsqueda por nombre / parte del nombre | 118–130 ms | 30–34 ms | 200 ms |
| Búsqueda por código | 123 ms | 25 ms | 200 ms |
| Código de barras exacto (lector) | 126 ms | 1–2 ms | 200 ms |
| Sin resultados (recorre todo) | 126 ms | 20 ms | 200 ms |
| Venta completa de 3 artículos (cobro, e-NCF, inventario, outbox) | 13 ms | 17 ms | 2 s |

Dos cambios en `CatalogoLocal.BuscarAsync`:
- **Código de barras exacto por índice primero** (del producto o de una conversión). Si existe, es la respuesta. Antes
  el `OR` con los `LIKE` obligaba a recorrer la tabla y a una subconsulta por fila.
- **Ordenar por `Nombre || ''`** en lugar de `Nombre`: con `ORDER BY Nombre LIMIT` SQLite recorría el índice de Nombre e
  iba a la tabla fila por fila para evaluar el `LIKE` (≈90 ms). Con la expresión recorre la tabla una vez (≈7 ms en
  SQLite puro) y ordena solo lo que coincide.

## Pendiente
- Bloquear la emisión cuando el reloj de la caja está muy desfasado (hoy solo se alerta; pendiente desde la fase 9).
- Pruebas de carga del servidor con decenas de cajas y de la búsqueda del panel con 50,000 productos.
- Escenario con respaldo local restaurado (requiere el respaldo de SQLite de la fase 14).
