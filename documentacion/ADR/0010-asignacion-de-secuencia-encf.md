# ADR 0010 — Asignación de secuencia e-NCF

**Estado:** aceptada (fase 8) · **modificada el 14/12/2026**

> **Cambio (14/12/2026):** la caja ya **no pide** bloques sola ni hay tamaño/umbral por tipo. El administrador asigna a
> mano el tramo Desde–Hasta de cada caja y comprobante (panel → Secuencias e-NCF → Cajas y comprobantes), dentro de un
> rango vigente y sin solaparse con otra caja ni con números anulados; la caja solo baja lo asignado. El panel avisa por
> caja cuando quedan 20 o menos. Lo que sigue sobre solicitudes, umbral y parámetros describe el diseño original.

## Contexto
- La caja vende sin conexión y cada venta necesita su e-NCF en el momento.
- La DGII autoriza rangos por tipo de comprobante, y cada rango vence.
- Un número no se puede repetir nunca. Si una caja no usa un número, ese número se anula ante la DGII con un ANECF.

## Decisión

### Pool en el servidor, bloques exclusivos por caja
- El administrador registra cada **rango autorizado**: tipo, desde, hasta y vencimiento.
- Hay un pool por tipo y los tipos nunca se mezclan. Los rangos de un mismo tipo no pueden solaparse.
- Tipos admitidos: E31, E32, E33, E34, E41, E43, E44 y E45. E46 y E47 no aplican a una ferretería.
- El servidor reparte **bloques contiguos y exclusivos**, empezando en `SiguienteLibre` del rango.
- Un número asignado nunca vuelve al pool.
- Se usa primero el rango vigente que vence antes. Un rango vencido no se reparte.
- Solo se puede eliminar un rango del que todavía no se asignó nada; sirve para corregir un error de carga.

### Concurrencia
- La asignación corre en una transacción que lee los rangos libres del tipo con `SELECT … FOR UPDATE`.
- Si otra caja pide a la vez, espera al COMMIT y lee el `SiguienteLibre` ya avanzado.
- Lo verifica una prueba: 12 solicitudes simultáneas de 3 cajas reciben bloques contiguos y sin solaparse.
- Sin el bloqueo, esa misma prueba falla porque se repiten números.

### Protocolo con la caja (siempre la inicia la caja)
- **Cuándo:** en cada sincronización, después de bajar los cambios y antes del latido.
  1. `GET /api/secuencias` devuelve los bloques **activos** de la caja y los parámetros que le aplican.
  2. La caja guarda los bloques que no tenía. Nunca toca los que ya tiene, porque ella lleva el consumo.
  3. Para cada tipo habilitado, si le quedan tantos números como el umbral o menos, envía `POST /api/secuencias/solicitar`.
- **Idempotencia:** la solicitud lleva un `SolicitudId` que genera la caja.
  - Si se repite, el servidor devuelve la misma asignación.
  - Si la respuesta se pierde, el bloque aparece en el siguiente `GET` y la caja no vuelve a pedir.
- **Acaparamiento:** el servidor no asigna si la caja dice tener más restantes que el umbral.
- **Sin números:** si no hay rango vigente o el tipo no está habilitado, la respuesta trae el motivo.
  - No es un error de la sincronización.
  - La caja lo muestra como aviso en Estado.

### Parámetros por tipo y por caja
- Cada tipo tiene un **tamaño de asignación** y un **umbral**. Puede haber un valor general y uno propio por caja.
- El umbral debe ser menor que el tamaño; si no, la caja pediría en cada sincronización.
- Valores de fábrica:
  - E32: 500 números, pide más con 100.
  - E31: 100 números, pide más con 20.
  - El resto: deshabilitado (50 y 10).
- Solo se habilita lo que se usa, porque las secuencias vencen y lo que tiene una caja no se puede pasar a otra.

### Consumo en la caja
- `secuencias_ncf` en SQLite guarda cada bloque y su `Siguiente`.
- La venta toma su e-NCF **en la misma transacción** que el número de venta, el inventario y el outbox.
  - Si algo falla, el número no se consume.
  - Si se confirma, no se repite.
- Se usa el bloque vigente que vence antes. Un bloque vencido no se usa nunca.
- Sin e-NCF del tipo, **ese tipo queda bloqueado**:
  - La venta no se cobra y no se guarda nada.
  - El carrito queda intacto para elegir otro comprobante.
  - El diálogo de cliente muestra los disponibles de cada tipo.
- La fecha que cuenta es la de la República Dominicana (UTC−4, `HoraDominicana`).

### Confirmación en el servidor
- Cada venta recibida debe traer un e-NCF que cumpla todo esto:
  - Pertenece a un bloque **asignado a esa caja** y del mismo tipo que la venta.
  - No se usó en otra venta. Además hay un índice único en `ventas.e_ncf`.
  - La fecha de la venta no pasa del vencimiento del bloque.
- Si no cumple alguna regla, la operación queda **rechazada** con su motivo (ADR 0009).
- El uso confirmado suma `Usadas` y `UltimaUsada` en la asignación.
- El latido informa el **último número usado** de cada bloque (`UltimaReportada`). Puede ir delante de lo confirmado por las ventas que siguen pendientes.

### Baja de una caja y conciliación
- Al dar de baja una caja, sus bloques quedan **congelados**. "Conciliar" separa tres grupos:
  - **Usadas:** ventas recibidas.
  - **Inciertas:** hasta el último número conocido (confirmado o informado), pero sin venta recibida. Nunca se reutilizan.
  - **Libres:** desde el siguiente hasta el final del bloque. Se deben anular ante la DGII (ANECF).
- El envío del ANECF pertenece a la fase 9. Hoy el panel muestra el tramo a anular y una alerta.

### Comprobante impreso
- Según los XSD de la DGII, E32 y E34 no tienen `FechaVencimientoSecuencia`.
- Los demás tipos imprimen "Válido hasta" en el ticket y en la factura carta.

## Alertas del panel
Se muestran en Secuencias e-NCF y en el Dashboard:
- No quedan números de un tipo habilitado.
- Quedan menos de dos asignaciones sin repartir.
- Un rango con números sin asignar vence en menos de 30 días.
- Hay bloques congelados pendientes de conciliar.
- Hay números libres por anular.

## Pendiente
- Envío del ANECF y estados fiscales hacia la caja (fase 9).
- Rangos que vencen con números sin asignar: hoy solo se alerta; anularlos es parte de la fase 9.
- E34 (notas de crédito) para devoluciones en la caja (fase 10).
- E41 y E43 que emite el servidor (fase 11).
- Bloquear la emisión si el reloj de la caja está muy desfasado (plan, sección 2). Hoy solo se alerta en el panel y en Estado.
