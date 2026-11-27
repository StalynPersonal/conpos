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
- **e-CF:** usa el `DescuentoMonto` total por ítem y valida contra los XSD (E32 y RFCE).
  - Pendiente: separar en `TablaSubDescuento` la parte en pesos (promoción) y la parte en porcentaje (manual).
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

## Sincronización y validación en el servidor
- Las promociones bajan a la caja como una entidad más (`promociones`, al final de `EnOrden`).
- La caja relee las promociones de su base:
  - al empezar cada venta;
  - cada 30 segundos mientras se arma.
- **Validación en el servidor:**
  - Exige que todo descuento de promoción venga de una promoción que conoce. La excepción es la oferta cotizada de
    una venta que viene de una cotización.
  - No exige que la promoción siga activa: la caja pudo vender sin conexión con la que tenía vigente (D9).
  - Los montos los valida el dominio: los descuentos no superan el importe y el total debe coincidir.
  - No recalcula el motor con la hora de la venta (ver pendientes).

## Panel, permisos e impresión
- Página `/admin/promociones` con el permiso de productos (D10):
  - lista con su estado (vigente, programada o inactiva);
  - formulario por tipo y editor de reglas;
  - simulador;
  - avisos cuando la oferta deja un producto por debajo de su costo promedio (D6: avisa, no impide).
- Reporte **Promociones** (grupo Ventas). Por cada promoción muestra:
  - ventas y unidades;
  - descuento cedido (con ITBIS);
  - venta neta, costo, ganancia y margen.
- Ticket y factura carta:
  - "Oferta: …" en cada línea;
  - la oferta de factura;
  - "Usted ahorró RD$ X".
- POS: la etiqueta de la oferta en la línea y "Usted ahorra" en los totales.
