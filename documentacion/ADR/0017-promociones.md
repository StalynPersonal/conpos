# ADR 0017 — Promociones

**Estado:** aceptada (fase 15). Plan y decisiones D1–D10 en `documentacion\PLAN_PROMOCIONES.txt`.

## Modelo
- `Promocion` (Comun.Dominio, `EntidadSincronizable`) tiene seis tipos:
  - precio especial;
  - porcentaje;
  - lleve N pague M;
  - segunda unidad con descuento;
  - paquete a precio fijo;
  - por monto de factura.
- Cada promoción guarda:
  - su vigencia: fechas, días (máscara de bits, bit 0 = domingo) y horario (puede cruzar la medianoche);
  - las listas de precios y sucursales donde aplica;
  - prioridad, tope por venta y los valores de su tipo;
  - reglas que la aplican por producto, categoría o marca, con exclusiones.
- Las listas y las reglas van en columnas JSON:
  - `jsonb` en PostgreSQL y texto en SQLite.
  - Son pocas y no se consultan por dentro, así que no se crearon tablas hijas que replicar.
- Una promoción con ventas no se borra: se desactiva. Duplicar crea una copia inactiva.

## Motor
`MotorPromociones` es una función pura. Lo usan:
- la caja, en cada cambio de la venta en curso, también sin conexión;
- el simulador del panel.

Por eso lo que muestra el simulador es lo mismo que cobra la caja.

Cómo decide:
- **D1, mejor para el cliente:** las promociones de línea no se acumulan.
  - Se elige con un algoritmo voraz: primero la que más ahorra en total.
  - Las que chocan con ella se recalculan con las líneas que quedan libres. Así un paquete o un 3x2 que comparte
    líneas compite bien.
  - Encima puede aplicar una sola promoción por monto de factura. Se calcula sobre lo que queda después de las
    ofertas de línea y del descuento manual.
- **D2, lista del cliente:** el cliente con lista propia paga lo menor entre su lista y la oferta, que por defecto es
  sobre Detalle (`ImporteDetalle`).
- **D4, unidad regalada:** en NxM y en paquetes se rebaja la unidad más barata.
- **D5, reparto del descuento de factura:** se prorratea entre las líneas, y la última absorbe el residuo. Así el
  ITBIS de cada ítem del e-CF queda bien.
- **Rendimiento:** 500 promociones y 50 líneas se calculan en menos de 50 ms (prueba de dominio).

## Venta
`LineaVenta` separa tres descuentos, todos en monto:

| Campo | Qué es |
|---|---|
| `DescuentoPromocion` | Oferta de línea, con su `PromocionId` y `PromocionNombre` |
| `DescuentoManual` | El % de F4 aplicado sobre el precio ya rebajado (D3) |
| `DescuentoFactura` | La parte de la línea en la promoción por monto de factura |

- `Descuento` es la suma de los tres.
- La venta guarda `PromocionFacturaId` y `PromocionFacturaNombre`.
- **Migración:** copia el descuento de las ventas anteriores a `descuento_manual` (servidor y caja).
- **e-CF:** `DescuentoMonto` es el total del ítem, y `TablaSubDescuento` lo separa:
  - la oferta de línea, en pesos (`$`);
  - el descuento manual, como porcentaje (`%`, con `SubDescuentoPorcentaje` y su monto);
  - la parte de la promoción por monto de factura, en pesos.
  - La suma de los subdescuentos es el `DescuentoMonto`. Valida contra los XSD (E32 y RFCE).
- **D3, descuento manual sobre una oferta:** siempre pide el PIN del supervisor, aunque esté dentro del límite del
  cajero.
- **D7, devoluciones:** sin cambios. Ya reembolsaban en proporción al total de la línea (lo que el cliente pagó).

## Cotizaciones (D8)
- La línea guarda el descuento de la oferta con la que se cotizó.
- Si al facturar se respeta el precio cotizado:
  - la línea conserva el precio de lista y la oferta cotizada, proporcional a la cantidad;
  - no lleva `PromocionId`, porque no hay una promoción vigente detrás;
  - así no aparece un precio unitario fraccionado (200/3 = 66.67 × 3 = 200.01).
- Con los precios de hoy, se aplican las promociones vigentes.

## Cotización: "los precios cambiaron"
- Al buscar una cotización, el total de hoy se calcula con los precios **y las promociones** de hoy: el mismo cálculo que
  haría la venta.
- Si la oferta sigue vigente, no avisa; si terminó, avisa con el total sin oferta.

## Sincronización y validación en el servidor
- Las promociones bajan a la caja como una entidad más (`promociones`, al final de `EnOrden`).
- La caja relee las promociones de su base:
  - al empezar cada venta;
  - cada 30 segundos mientras se arma.
- **Validación en el servidor** (`VerificadorPromociones`, con el mismo motor):
  - Todo descuento de promoción debe venir de una promoción que el servidor conoce. La excepción es la oferta cotizada
    de una venta que viene de una cotización.
  - **Si la promoción no cambió desde la hora de la venta**, se recalcula:
    - tenía que estar vigente a esa hora y en la sucursal de la caja;
    - lo que la caja descontó con ella no puede superar lo que da esa promoción sola sobre la venta (un centavo de
      tolerancia por línea). Lo mismo para la promoción por monto de factura.
    - Se usa "esa promoción sola" como tope porque la caja eligió entre varias: el descuento de cada una nunca puede
      pasar de lo que daría si fuera la única.
  - **Si la promoción cambió después de la venta** (se editó o desactivó), se acepta lo que la caja tenía vigente: pudo
    vender sin conexión con la versión anterior (D9).
  - Además, el dominio valida que los descuentos no superen el importe y que el total coincida.

## Panel, permisos e impresión
- Página `/admin/promociones` con el permiso de productos (D10):
  - lista con su estado (vigente, programada o inactiva);
  - formulario por tipo y editor de reglas;
  - simulador;
  - avisos cuando la oferta deja un producto por debajo de su costo promedio (D6: avisa, no impide).
- La ficha del producto muestra las promociones activas que lo alcanzan (por el producto, su categoría o su marca).
- Reporte **Promociones** en el panel (grupo Ventas) y en la caja (solo esta caja, sin costo). Por cada promoción muestra:
  - ventas y unidades;
  - descuento cedido (con ITBIS);
  - venta neta, costo, ganancia y margen.
- Ticket y factura carta:
  - "Oferta: …" en cada línea;
  - la oferta de factura;
  - "Usted ahorró RD$ X".
- POS: la etiqueta de la oferta en la línea y "Usted ahorra" en los totales.
