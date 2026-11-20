# ADR 0004 — Decimales en SQLite como enteros escalados

**Estado:** aceptada (fase 3)

## Contexto
SQLite no tiene tipo decimal. EF Core guarda `decimal` como TEXT, y entonces:
- `SUM`, `AVG` y `ORDER BY` en SQL fallan o convierten a REAL (punto flotante) y pierden exactitud.
- Los totales de caja, el cuadre y los reportes locales necesitan sumar montos exactos.

## Decisión
- En la caja, **todo** `decimal` y `decimal?` se guarda como INTEGER multiplicado por 10.000 (4 decimales),
  mediante una convención global (`GuardarDecimalesComoEnteros` en `CajaDbContext.ConfigureConventions`).
- El redondeo al guardar es `MidpointRounding.AwayFromZero`.
- En PostgreSQL (servidor) se usa `numeric` normal.

## Fechas (agregado en la fase 5)
- SQLite tampoco ordena ni compara `DateTimeOffset`: EF lo guarda como TEXT y un `ORDER BY` falla.
  Lo detectaron las pruebas al ordenar movimientos por fecha.
- En la caja, todo `DateTimeOffset` se guarda como INTEGER con los **ticks UTC**
  (convención `GuardarFechasComoTicksUtc`). ConPOS trabaja siempre en UTC.
- Como todavía no había cajas en producción, las migraciones de la caja se regeneraron en una sola
  `Inicial` con los tipos correctos.

## Consecuencias
- Las sumas y comparaciones en SQL son exactas (lo verifican las pruebas de `DecimalesSqliteTests`).
- 4 decimales alcanzan para precios (2) y cantidades fraccionadas (metros, libras). Si algún dato
  necesita más precisión, habrá que configurarlo aparte.
- Rango máximo: unos ±922 mil millones de millones, sin riesgo práctico.
