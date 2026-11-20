# ADR 0006 — Precios con ITBIS incluido, escalones por cantidad y conversiones

**Estado:** aceptada (fase 4)

## Precios
- Los precios se guardan **con ITBIS incluido**, que es como se maneja normalmente en el comercio al detalle en RD.
  `Itbis.Desglosar` calcula la base imponible (redondeada a 2 decimales) y el ITBIS (la diferencia),
  así que base + ITBIS siempre da exactamente el total.
- Tasas: 18% (general), 16% (reducida) y exento, por producto.
- Cada precio es un **escalón**: lista + "desde cantidad" (en unidad base) + precio por unidad base.
  - En una lista se aplica el escalón con la mayor cantidad mínima que no supere lo vendido.
    Ejemplo en la lista Detalle: desde 0 → 545; desde 10 → 520 ("Mayorista"). El precio por volumen se aplica solo.
  - La lista predeterminada (Detalle) aplica a todos y **debe** tener un escalón desde 0.
  - Una lista asignada al cliente (por ejemplo Contratistas, en la fase 10) tiene prioridad si tiene un
    escalón aplicable; si no, se usa la predeterminada.
- La regla está en un solo lugar, `CalculadoraPrecio` (`ConPOS.Comun.Dominio`), y la usan el servidor
  (simulador del panel) y la caja (POS sin conexión). Así nunca calculan distinto.

## Unidades y conversiones
- Cada producto tiene una **unidad base**, que es en la que se lleva el inventario. No se puede cambiar
  después de creado el producto.
- Las presentaciones son conversiones (por ejemplo 1 CAJA = 50 UND) y cada una puede tener su propio
  código de barras. Escanear el código de la caja sugiere vender por caja.
- Si la unidad no permite decimales, no se aceptan fracciones. Metro, pie, libra, kilo y galón sí las permiten.

## Sincronización
- `ConversionUnidad` y `PrecioProducto` son entidades sincronizables propias, con su `ChangeVersion`.
  Un cambio de precio solo hace que las cajas descarguen ese precio, no el producto completo.
- Al reemplazar precios o conversiones, las que ya no van se eliminan de forma lógica (`Eliminado`),
  para que las cajas también se enteren.
- Los índices únicos de código y código de barras se filtran por `eliminado = false`: un producto
  borrado no bloquea que su código se vuelva a usar.
