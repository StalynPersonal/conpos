# Base de datos de ConPOS

Esta guía describe la base de datos de ConPOS: para qué sirve cada tabla y qué significa cada uno de sus campos. Está pensada para conocer el modelo de datos sin leer el código.

ConPOS tiene **dos bases de datos**:

- **La del servidor (PostgreSQL):** es la base central y la fuente de verdad. El panel de administración (`/admin`) escribe aquí y aquí se consolidan las ventas, el inventario, las finanzas y el estado fiscal de todas las cajas.
- **La de cada caja (SQLite):** una por terminal de punto de venta. La caja funciona **sin conexión** y guarda localmente lo que necesita para vender; cuando sincroniza, **envía** sus operaciones al servidor y **recibe** el catálogo y los saldos actualizados.

Las dos bases comparten las mismas entidades de negocio (código de dominio común). Las diferencias clave:

- El **catálogo** (productos, precios, clientes, promociones…) se crea en el servidor y se **replica** a las cajas con un contador de versión (`change_version`); las cajas solo leen esa parte.
- Las **operaciones** (ventas, abonos, turnos, devoluciones…) nacen en la caja y **suben** al servidor por una cola de salida (outbox); el servidor las consolida.
- La caja tiene tablas propias que el servidor no necesita (cola de salida, cursores de sincronización, configuración local) y el servidor tiene tablas que la caja no necesita (compras, cuentas por pagar, rangos de secuencias, auditoría consolidada…).

Cómo leer cada ficha de tabla: el encabezado trae el **nombre real de la tabla** y, entre paréntesis, el nombre de la entidad; debajo, una línea de propósito y una tabla **Campo · Tipo · Descripción** con sus columnas de negocio. Los campos que se repiten en casi todas las tablas (clave, versión, auditoría, borrado lógico) se explican **una sola vez** al inicio de cada base, en "Campos comunes", y no se repiten en cada ficha.

---
## Base de datos del servidor (PostgreSQL)

La base central de ConPOS corre sobre **PostgreSQL**. Es la fuente de verdad de todo el sistema: el panel de administración escribe aquí y las cajas (POS) sincronizan contra ella (reciben el catálogo replicado y envían sus ventas, turnos, abonos, etc.). Todos los nombres de **tabla y columna están en `snake_case`** (la propiedad C# va en PascalCase: `change_version` ↔ `ChangeVersion`). Los identificadores son UUID (tipo `uuid`), los importes `numeric` y las fechas `timestamp with time zone`. Usa la extensión `pg_trgm` (búsqueda por semejanza en código y nombre de producto) y una secuencia global `sync_version`.

### Campos comunes (auditoría y sincronización)

Para no repetirlos en cada tabla, estos campos aparecen en casi todas las entidades y significan siempre lo mismo:

| Campo | Tipo | Descripción |
|---|---|---|
| `id` | GUID | Clave primaria de la fila. Es un UUID v7 (ordenado por tiempo) generado en el origen (caja o servidor), único globalmente sin coordinación. Clave primaria de **todas** las tablas salvo donde se indique. |
| `change_version` | entero largo | Contador global creciente que el servidor sube en cada cambio de la entidad. Las cajas piden "lo que cambió desde la versión X" y así replican solo lo nuevo. Solo lo tienen las entidades maestras que bajan a las cajas. |
| `eliminado` | booleano | Borrado lógico (tombstone): la fila nunca se borra físicamente; se marca `eliminado = true` para que las cajas sepan que deben quitarla. Solo en las entidades que se replican. |
| `creado_en` / `creado_por` | fecha/hora · texto(100) | Cuándo y qué usuario creó la fila (auditoría; lo completa la infraestructura al guardar). |
| `modificado_en` / `modificado_por` | fecha/hora · texto(100) | Cuándo y quién modificó la fila por última vez (nulos si nunca se modificó). |

A lo largo del documento:
- **"Incluye además los campos comunes de auditoría y sincronización."** = la tabla tiene `change_version`, `eliminado`, `creado_en`, `creado_por`, `modificado_en`, `modificado_por` (entidad maestra replicada a las cajas).
- **"Incluye además los campos comunes de auditoría."** = la tabla tiene solo `creado_en`, `creado_por`, `modificado_en`, `modificado_por` (no se replica, no tiene `change_version` ni `eliminado`).
- Las tablas de movimientos y de detalle (líneas, pagos, etc.) normalmente **no llevan** ninguno de estos campos: solo tienen `id` y sus columnas de negocio; en ese caso se indica expresamente.

---

## Catálogo de productos

### productos (Producto)
Producto que se vende: su identidad (código, código de barras, nombre), su clasificación y sus reglas básicas. Se replica a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `codigo` | texto(30) | Código interno del producto, único (en mayúsculas). |
| `codigo_barras` | texto(50) | Código de barras principal (opcional); único entre productos vigentes. |
| `nombre` | texto(200) | Nombre del producto. |
| `descripcion` | texto(500) | Descripción ampliada (opcional). |
| `categoria_id` | GUID | FK → categorias: categoría a la que pertenece. |
| `marca_id` | GUID | FK → marcas: marca (opcional). |
| `unidad_base_id` | GUID | FK → unidades: unidad base en la que se lleva el inventario. |
| `tasa_itbis` | enum TasaItbis | Tasa de ITBIS: `0` Exento, `16` Reducida, `18` General. |
| `stock_minimo` | decimal | Existencia mínima deseada (alimenta el reporte de reposición). |
| `es_kit` | booleano | Verdadero si es un kit: no tiene existencia propia; su inventario son sus componentes. |
| `activo` | booleano | Si el producto está activo (se puede vender). |

Incluye además los campos comunes de auditoría y sincronización.

### categorias (Categoria)
Categoría de productos (ej. "Plomería", "Eléctrico"). Catálogo del panel replicado a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(100) | Nombre de la categoría. |
| `activa` | booleano | Si está activa. |

Incluye además los campos comunes de auditoría y sincronización.

### marcas (Marca)
Marca comercial de los productos. Catálogo del panel replicado a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(100) | Nombre de la marca. |
| `activa` | booleano | Si está activa. |

Incluye además los campos comunes de auditoría y sincronización.

### producto_codigos_barras (CodigoBarrasAlterno)
Códigos de barras adicionales del mismo producto (misma unidad base): la misma botella de dos distribuidores, la etiqueta vieja y la nueva, etc. Escanear cualquiera vende el mismo producto.

| Campo | Tipo | Descripción |
|---|---|---|
| `producto_id` | GUID | FK → productos: producto al que pertenece el código. |
| `codigo` | texto(50) | Código de barras alterno (único entre los vigentes). |

Incluye además los campos comunes de auditoría y sincronización.

### producto_componentes (ComponenteKit)
Componentes de un kit (fase 16): cuántas unidades base de cada componente lleva una unidad del kit (ej. "Kit de plomería" = 2 tubos + 4 codos + 1 pegamento).

| Campo | Tipo | Descripción |
|---|---|---|
| `kit_id` | GUID | FK → productos: producto que actúa como kit. |
| `componente_id` | GUID | FK → productos: producto que es componente. |
| `cantidad` | decimal | Unidades base del componente por cada unidad base del kit. |

Incluye además los campos comunes de auditoría y sincronización.

### producto_imagenes (ProductoImagen)
Imagen del producto para el POS táctil (una por producto). Va en tabla aparte con su propia `change_version`, para que la imagen baje a las cajas solo cuando se gestiona.

| Campo | Tipo | Descripción |
|---|---|---|
| `producto_id` | GUID | FK → productos: producto de la imagen (único entre las vigentes). |
| `datos` | binario (bytea) | Bytes de la imagen (redimensionada a ~400px; tope ~200 KB). |
| `content_type` | texto(30) | Tipo MIME: `image/jpeg`, `image/png` o `image/webp`. |
| `ancho` | entero | Ancho en píxeles. |
| `alto` | entero | Alto en píxeles. |

Incluye además los campos comunes de auditoría y sincronización.

### motivos_devolucion (MotivoDevolucion)
Catálogo de motivos de devolución que el cajero elige al hacer una nota de crédito (ej. "Producto defectuoso"). Se administra en el panel y se replica a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(100) | Texto del motivo. |
| `activo` | booleano | Si está disponible para elegir. |

Incluye además los campos comunes de auditoría y sincronización.

---

## Precios y unidades

### unidades (Unidad)
Unidad de medida (UND, M, LB, CAJA...). Si no permite decimales, el producto solo se vende en enteros.

| Campo | Tipo | Descripción |
|---|---|---|
| `codigo` | texto(10) | Código corto (solo letras y números), único entre las vigentes. |
| `nombre` | texto(50) | Nombre de la unidad (ej. "Metro"). |
| `permite_decimales` | booleano | Si admite cantidades con decimales. |
| `activa` | booleano | Si está activa. |

Incluye además los campos comunes de auditoría y sincronización.

### producto_conversiones (ConversionUnidad)
Presentaciones de venta de un producto distintas de su unidad base (ej. 1 CAJA = 50 UND, factor 50).

| Campo | Tipo | Descripción |
|---|---|---|
| `producto_id` | GUID | FK → productos: producto al que aplica. |
| `unidad_id` | GUID | FK → unidades: unidad de la presentación. |
| `factor` | decimal | Cuántas unidades base contiene esta presentación. |
| `codigo_barras` | texto(50) | Código de barras propio de la presentación (opcional). |

Incluye además los campos comunes de auditoría y sincronización.

### listas_precio (ListaPrecio)
Lista de precios. La predeterminada ("Detalle") aplica a todos; otra lista (ej. "Contratistas") se asigna a clientes concretos y tiene prioridad cuando tiene precio.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(80) | Nombre de la lista. |
| `es_predeterminada` | booleano | Si es la lista por defecto (no se puede desactivar). |
| `activa` | booleano | Si está activa. |

Incluye además los campos comunes de auditoría y sincronización.

### producto_precios (PrecioProducto)
Escalón de precio: en una lista, desde cierta cantidad mínima (en unidad base) cada unidad base cuesta el precio indicado (con ITBIS). Permite precios por volumen.

| Campo | Tipo | Descripción |
|---|---|---|
| `producto_id` | GUID | FK → productos: producto. |
| `lista_precio_id` | GUID | FK → listas_precio: lista a la que pertenece el precio. |
| `cantidad_minima` | decimal | Cantidad base a partir de la cual aplica este precio. |
| `precio` | decimal | Precio por unidad base (con ITBIS si la empresa lo incluye). |
| `etiqueta` | texto(40) | Rótulo del escalón (ej. "Mayorista"), opcional. |

Incluye además los campos comunes de auditoría y sincronización.

---

## Promociones

### promociones (Promocion)
Promoción (fase 15): se administra en el servidor y se replica a las cajas, que la aplican solas al vender (también sin conexión). Una promoción con ventas no se borra, se desactiva.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(60) | Nombre que sale en la línea de la venta y en el ticket. |
| `tipo` | enum TipoPromocion | `1` PrecioEspecial, `2` Porcentaje, `3` LleveNPagueM, `4` SegundaUnidad, `5` Paquete, `6` MontoFactura. |
| `desde` | fecha | Fecha de inicio de vigencia. |
| `hasta` | fecha | Fecha final (opcional; vacío = sin fin). |
| `dias_semana` | entero | Días en que aplica como máscara de bits (bit 0 = domingo … bit 6 = sábado; 127 = todos). |
| `hora_desde` | hora | Hora de inicio del horario diario (opcional). |
| `hora_hasta` | hora | Hora de fin del horario diario (opcional). |
| `listas_precio` | JSON (jsonb) | Listas de precio a las que aplica; vacío = solo la predeterminada. |
| `sucursales` | JSON (jsonb) | Sucursales donde aplica; vacío = todas. |
| `reglas` | JSON (jsonb) | A qué productos/categorías/marcas aplica (incluye/excluye, precio y cantidad). |
| `prioridad` | entero | Prioridad para resolver solapamientos (0–100). |
| `tope_por_venta` | decimal | Máximo de unidades/paquetes beneficiados por venta (opcional). |
| `porcentaje` | decimal | Porcentaje de descuento (tipos Porcentaje, SegundaUnidad, MontoFactura). |
| `lleve_n` | entero | N de "lleve N" (NxM y segunda unidad). |
| `pague_m` | entero | M de "pague M" (NxM). |
| `precio_paquete` | decimal | Precio fijo del paquete (tipo Paquete). |
| `monto_minimo` | decimal | Mínimo de factura para activar la promoción de factura. |
| `descuento_monto` | decimal | Descuento en monto de la promoción de factura (alternativa al porcentaje). |
| `activa` | booleano | Si la promoción está activa. |

Incluye además los campos comunes de auditoría y sincronización.

---

## Clientes y cuentas por cobrar

### clientes (Cliente)
Cliente. Se administra en el panel y se replica a las cajas. El crédito se habilita por cliente con límite y plazo; el saldo lo mantiene el servidor.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(150) | Nombre o razón social. |
| `documento` | texto(11) | RNC (9 dígitos) o cédula (11), sin guiones; único entre clientes. |
| `telefono` | texto(30) | Teléfono (opcional). |
| `correo` | texto(100) | Correo (opcional). |
| `direccion` | texto(200) | Dirección (opcional). |
| `tipo_comprobante` | enum TipoComprobanteFiscal | Comprobante que se propone al venderle: `31` Crédito fiscal, `32` Consumo, `44` Regímenes especiales, `45` Gubernamental. |
| `lista_precio_id` | GUID | FK → listas_precio: lista propia del cliente (opcional; null = predeterminada). |
| `credito_habilitado` | booleano | Si puede comprar a crédito. |
| `limite_credito` | decimal | Tope de crédito. |
| `dias_credito` | entero | Plazo en días de sus facturas a crédito. |
| `saldo` | decimal | Lo que debe (suma de cuentas por cobrar pendientes), según el servidor. |
| `saldo_a_favor` | decimal | Pagos recibidos de más (se descuentan de su próxima deuda). |
| `activo` | booleano | Si el cliente está activo. |

Incluye además los campos comunes de auditoría y sincronización.

### cuentas_cobrar (CuentaPorCobrar)
Factura a crédito (o nota de débito) pendiente de cobro (flujo 3.18). La crea el servidor al recibir una venta a crédito y la replica a las cajas, que la muestran al registrar abonos. El `id` es el de la venta/nota que la origina.

| Campo | Tipo | Descripción |
|---|---|---|
| `cliente_id` | GUID | FK → clientes: cliente que debe. |
| `terminal_id` | GUID | Caja que originó el documento. |
| `numero_venta` | texto(20) | Número legible de la venta o nota de débito. |
| `e_ncf` | texto(13) | e-NCF del documento de origen (opcional). |
| `fecha` | fecha/hora | Fecha del documento. |
| `vencimiento` | fecha | Fecha límite de pago. |
| `monto` | decimal | Monto original de la cuenta. |
| `saldo` | decimal | Saldo pendiente (baja con abonos y devoluciones). |
| `estado` | texto(20) | `Pendiente` o `Saldada`. |

Incluye además los campos comunes de auditoría y sincronización.

### abonos (Abono)
Abono de un cliente a sus facturas a crédito, cobrado en una caja (flujo 3.18). Genera un recibo de ingreso (no es un e-CF). La caja propone a qué facturas aplicarlo; el servidor aplica con los saldos reales.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | FK → terminales: caja donde se cobró. |
| `numero_caja` | entero | Número de la caja. |
| `codigo_caja` | texto(4) | Prefijo "{códigoSucursal}{nºcaja}" del número (ej. 0101); vacío en recibos anteriores. |
| `turno_id` | GUID | Turno en que se cobró. |
| `numero` | entero largo | Consecutivo del recibo en esa caja. |
| `fecha` | fecha/hora | Fecha del abono. |
| `cliente_id` | GUID | FK → clientes: cliente que abona. |
| `cliente_nombre` | texto(150) | Nombre del cliente (copia). |
| `monto` | decimal | Monto del abono. |
| `metodo` | texto(20) | Forma de pago: Efectivo, Tarjeta, Transferencia o Cheque (no Crédito). |
| `referencia` | texto(60) | Referencia del pago (opcional). |
| `sin_aplicar` | decimal | Parte del abono que no se aplicó a facturas (queda como saldo a favor). |
| `usuario` | texto(50) | Usuario que registró el abono. |

No lleva campos de auditoría ni sincronización (solo `id`). Clave única: (`terminal_id`, `numero`).

### abono_aplicaciones (AplicacionAbono)
A qué cuenta por cobrar se aplicó cada parte de un abono.

| Campo | Tipo | Descripción |
|---|---|---|
| `abono_id` | GUID | FK → abonos: abono del que proviene. |
| `cuenta_id` | GUID | FK → cuentas_cobrar: factura a la que se aplicó. |
| `monto` | decimal | Monto aplicado a esa factura. |

No lleva campos de auditoría ni sincronización (solo `id`).

### cliente_equivalencias (EquivalenciaCliente)
Cliente creado en una caja cuyo RNC/cédula ya existía en el servidor: su `id` (el de la caja) apunta al cliente existente, para registrar sus ventas/abonos a nombre del real.

| Campo | Tipo | Descripción |
|---|---|---|
| `cliente_id` | GUID | FK → clientes: cliente real al que equivale. |
| `terminal_id` | GUID | Caja que creó el duplicado. |
| `fecha` | fecha/hora | Cuándo se detectó la equivalencia. |

No lleva campos de auditoría ni sincronización (solo `id`). El `id` es el que generó la caja para el cliente duplicado.

---

## Suplidores y compras

### suplidores (Suplidor)
Proveedor de mercancía o servicios. Se replica a las cajas (nombre y documento) para poder pagarle en efectivo desde la caja.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(150) | Nombre del suplidor. |
| `documento` | texto(11) | RNC o cédula, sin guiones; único. |
| `telefono` | texto(30) | Teléfono (opcional). |
| `correo` | texto(100) | Correo (opcional). |
| `direccion` | texto(200) | Dirección (opcional). |
| `dias_credito` | entero | Plazo de pago habitual de sus facturas a crédito. |
| `informal` | booleano | Persona física sin comprobantes: sus compras se respaldan con un E41 que emite la empresa. |
| `activo` | booleano | Si está activo. |

Incluye además los campos comunes de auditoría y sincronización.

### ordenes_compra (OrdenCompra)
Orden de compra al suplidor (flujo 3.16). Se recibe total o parcialmente.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero largo | Consecutivo de la orden (texto OC-000000). |
| `suplidor_id` | GUID | FK → suplidores: proveedor. |
| `almacen_id` | GUID | FK → almacenes: almacén que recibirá. |
| `fecha` | fecha/hora | Fecha de la orden. |
| `notas` | texto(500) | Notas (opcional). |
| `estado` | texto(20) | `Pendiente`, `Parcial`, `Recibida` o `Cancelada`. |

Incluye además los campos comunes de auditoría.

### orden_compra_lineas (LineaOrdenCompra)
Renglón de una orden de compra.

| Campo | Tipo | Descripción |
|---|---|---|
| `orden_compra_id` | GUID | FK → ordenes_compra: orden a la que pertenece. |
| `producto_id` | GUID | FK → productos: producto pedido. |
| `codigo` | texto(30) | Código del producto (copia). |
| `descripcion` | texto(200) | Descripción (copia). |
| `cantidad` | decimal | Cantidad pedida. |
| `costo_esperado` | decimal | Costo unitario esperado. |
| `recibida` | decimal | Cantidad ya recibida contra esta línea. |

No lleva campos de auditoría ni sincronización (solo `id`).

### recepciones_compra (RecepcionCompra)
Recepción de mercancía con la factura del suplidor (flujo 3.16). Da entrada al inventario al costo (sin ITBIS) y recalcula el costo promedio; a crédito genera una cuenta por pagar.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero largo | Consecutivo de la recepción (texto RC-000000). |
| `suplidor_id` | GUID | FK → suplidores: proveedor. |
| `orden_compra_id` | GUID | FK → ordenes_compra: orden que se recibe (opcional). |
| `almacen_id` | GUID | FK → almacenes: almacén que recibe. |
| `fecha` | fecha/hora | Fecha de la recepción. |
| `comprobante` | enum ComprobanteCompra | `1` del suplidor, `2` compra E41 (suplidor informal), `3` gasto menor E43, `4` ninguno. |
| `ncf_suplidor` | texto(13) | NCF/e-NCF de la factura del suplidor. |
| `e_ncf` | texto(13) | e-NCF del comprobante de compras (E41) que emite la empresa (único). |
| `fecha_comprobante` | fecha | Fecha de la factura del suplidor. |
| `condicion` | texto(20) | Condición de pago: `Contado` o `Credito`. |
| `vencimiento` | fecha | Vencimiento si es a crédito (opcional). |
| `tipo_bien_servicio` | entero | Clasificación 606 de la DGII (01–11; ver notas_suplidor). |
| `subtotal` | decimal | Base sin ITBIS. |
| `itbis` | decimal | ITBIS de la compra. |
| `total` | decimal | Total (subtotal + ITBIS). |
| `porcentaje_isr_retenido` | decimal | % de ISR retenido al suplidor informal. |
| `itbis_retenido` | decimal | ITBIS retenido. |
| `isr_retenido` | decimal | ISR retenido. |
| `diferencia_autorizada_por` | texto(50) | Quién autorizó una diferencia con la orden (opcional). |
| `motivo_diferencia` | texto(300) | Motivo de la diferencia (opcional). |
| `referencia` | texto(60) | Referencia libre (conduce del suplidor, nota de remisión…). |

Incluye además los campos comunes de auditoría.

### recepcion_compra_lineas (LineaRecepcion)
Renglón de una recepción de compra (producto que entra al inventario).

| Campo | Tipo | Descripción |
|---|---|---|
| `recepcion_id` | GUID | FK → recepciones_compra: recepción a la que pertenece. |
| `producto_id` | GUID | FK → productos: producto recibido. |
| `codigo` | texto(30) | Código del producto (copia). |
| `descripcion` | texto(200) | Descripción (copia). |
| `orden` | entero | Orden del renglón en la recepción. |
| `cantidad` | decimal | Cantidad recibida (en unidad base). |
| `costo_unitario` | decimal | Costo por unidad base (sin ITBIS). |
| `tasa_itbis` | enum TasaItbis | Tasa de ITBIS del producto (`0`/`16`/`18`). |
| `itbis` | decimal | ITBIS del renglón. |
| `subtotal` | decimal | Costo × cantidad (sin ITBIS). |
| `fecha_vencimiento` | fecha | Vencimiento del producto recibido (opcional; alimenta el reporte de próximos a vencer). |

No lleva campos de auditoría ni sincronización (solo `id`).

### notas_suplidor (NotaSuplidor)
Nota de crédito o débito que emite un suplidor sobre una de sus facturas. La de crédito puede traer la devolución de mercancía y rebaja las cuentas por pagar; la de débito crea una cuenta por pagar nueva.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero largo | Consecutivo (texto NCS-/NDS-000000). |
| `tipo` | texto(20) | `NotaCredito` o `NotaDebito`. |
| `suplidor_id` | GUID | FK → suplidores: proveedor. |
| `fecha` | fecha/hora | Fecha de registro. |
| `fecha_comprobante` | fecha | Fecha del comprobante del suplidor. |
| `ncf` | texto(13) | NCF de la nota, emitido por el suplidor. |
| `ncf_modificado` | texto(13) | NCF de la factura del suplidor que modifica. |
| `tipo_bien_servicio` | entero | Clasificación 606 de la DGII. |
| `subtotal` | decimal | Base sin ITBIS. |
| `itbis` | decimal | ITBIS de la nota. |
| `motivo` | texto(200) | Motivo de la nota. |
| `almacen_id` | GUID | FK → almacenes: almacén del que sale la mercancía devuelta (solo si hay líneas). |
| `usuario` | texto(100) | Usuario que la registró. |

Incluye además los campos comunes de auditoría. Clave única: `numero`, y (`suplidor_id`, `ncf`).

### nota_suplidor_lineas (LineaDevolucionCompra)
Producto devuelto al suplidor en una nota de crédito: sale del inventario al costo promedio.

| Campo | Tipo | Descripción |
|---|---|---|
| `nota_id` | GUID | FK → notas_suplidor: nota a la que pertenece. |
| `producto_id` | GUID | FK → productos: producto devuelto. |
| `cantidad` | decimal | Cantidad devuelta (unidad base). |
| `costo_unitario` | decimal | Lo que el suplidor acredita por unidad (sin ITBIS). |

No lleva campos de auditoría ni sincronización (solo `id`).

### nota_suplidor_aplicaciones (AplicacionNotaSuplidor)
A qué cuenta por pagar se aplicó cada parte de una nota de crédito de suplidor.

| Campo | Tipo | Descripción |
|---|---|---|
| `nota_id` | GUID | FK → notas_suplidor: nota de crédito aplicada. |
| `cuenta_id` | GUID | FK → cuentas_pagar: factura rebajada. |
| `monto` | decimal | Monto aplicado. |

No lleva campos de auditoría ni sincronización (solo `id`).

---

## Finanzas (cuentas por pagar y gastos)

### cuentas_pagar (CuentaPorPagar)
Factura de un suplidor pendiente de pago (flujo 3.19). La origina una recepción, un gasto a crédito o una nota de débito del suplidor.

| Campo | Tipo | Descripción |
|---|---|---|
| `suplidor_id` | GUID | FK → suplidores: proveedor. |
| `origen` | texto(20) | De dónde viene: `Compra`, `Gasto` o `NotaDebito`. |
| `origen_id` | GUID | Id del documento de origen (recepción, gasto o nota). |
| `documento` | texto(30) | NCF del suplidor o número interno. |
| `fecha` | fecha/hora | Fecha de la factura. |
| `vencimiento` | fecha | Fecha de vencimiento. |
| `monto` | decimal | Monto original. |
| `saldo` | decimal | Saldo pendiente. |
| `estado` | texto(20) | `Pendiente` o `Pagada`. |

Incluye además los campos comunes de auditoría. Clave única: (`origen`, `origen_id`).

### pagos_suplidor (PagoSuplidor)
Pago a un suplidor, aplicado a una o varias facturas (de la más antigua a la más nueva).

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero largo | Consecutivo (texto PS-000000). |
| `suplidor_id` | GUID | FK → suplidores: proveedor pagado. |
| `fecha` | fecha/hora | Fecha del pago. |
| `monto` | decimal | Monto pagado. |
| `metodo` | texto(20) | `Efectivo`, `Transferencia`, `Cheque` o `Tarjeta`. |
| `referencia` | texto(60) | Referencia del pago (obligatoria salvo en efectivo). |
| `usuario` | texto(50) | Usuario que lo registró. |

Incluye además los campos comunes de auditoría.

### pago_suplidor_aplicaciones (AplicacionPagoSuplidor)
A qué cuenta por pagar se aplicó cada parte de un pago a suplidor.

| Campo | Tipo | Descripción |
|---|---|---|
| `pago_id` | GUID | FK → pagos_suplidor: pago del que proviene. |
| `cuenta_id` | GUID | FK → cuentas_pagar: factura pagada. |
| `monto` | decimal | Monto aplicado. |

No lleva campos de auditoría ni sincronización (solo `id`).

### gastos (Gasto)
Gasto (flujo 3.20). Puede venir de una salida de efectivo de una caja (queda "por clasificar" hasta que el administrador le pone categoría y comprobante) o registrarse en el panel.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero largo | Consecutivo (texto G-000000), único. |
| `fecha` | fecha/hora | Fecha del gasto. |
| `categoria_id` | GUID | FK → categorias_gasto: categoría (null mientras está por clasificar). |
| `tipo_bien_servicio` | entero | Clasificación 606 de la DGII. |
| `descripcion` | texto(300) | Descripción del gasto. |
| `proveedor_nombre` | texto(150) | Nombre del proveedor (opcional). |
| `proveedor_documento` | texto(11) | RNC/cédula del proveedor (opcional). |
| `comprobante` | enum ComprobanteCompra | `1` del suplidor, `3` gasto menor E43, `4` ninguno. |
| `ncf` | texto(13) | NCF del proveedor (si lleva comprobante del suplidor). |
| `e_ncf` | texto(13) | e-NCF del comprobante de gastos menores (E43) que emite la empresa (único). |
| `subtotal` | decimal | Base sin ITBIS. |
| `itbis` | decimal | ITBIS. |
| `total` | decimal | Total. |
| `metodo` | texto(20) | Forma de pago: `EfectivoCaja`, `Efectivo`, `Transferencia`, `Cheque`, `Tarjeta` o `Credito`. |
| `suplidor_id` | GUID | FK → suplidores: suplidor al que se le debe (gasto a crédito). |
| `vencimiento` | fecha | Vencimiento si es a crédito. |
| `terminal_id` | GUID | FK → terminales: caja de la que salió el efectivo (opcional). |
| `movimiento_caja_id` | GUID | Movimiento de caja que originó el gasto (único; opcional). |
| `por_clasificar` | booleano | Verdadero mientras falta asignarle categoría/comprobante. |
| `usuario` | texto(50) | Usuario que lo registró. |

Incluye además los campos comunes de auditoría.

### categorias_gasto (CategoriaGasto)
Categoría de gasto (luz, alquiler, agua, transporte, compras menores…), con el tipo 606 que se propone al registrar el gasto.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(80) | Nombre de la categoría (único). |
| `tipo_bien_servicio` | entero | Clasificación 606 que se propone (01–11). |
| `activa` | booleano | Si está activa. |

Incluye además los campos comunes de auditoría.

---

## Ventas y pagos

### ventas (Venta)
Venta hecha en una caja (factura). Es inmutable una vez registrada (los errores se corrigen con una nota de crédito). Guarda copia de precio, descripción e ITBIS de cada línea.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | FK → terminales: caja que la emitió. |
| `numero_caja` | entero | Número de la caja. |
| `codigo_caja` | texto(4) | Prefijo "{códigoSucursal}{nºcaja}" del número de factura (ej. 0101). |
| `turno_id` | GUID | FK → turnos: turno en que se hizo. |
| `numero` | entero largo | Consecutivo de la venta en esa caja (sin huecos). |
| `fecha` | fecha/hora | Fecha de la venta. |
| `usuario_id` | GUID | Usuario (cajero) que la hizo. |
| `usuario` | texto(50) | Nombre de usuario (copia). |
| `cliente_id` | GUID | FK → clientes: cliente registrado (obligatorio a crédito; opcional). |
| `cliente_nombre` | texto(150) | Nombre del cliente ("Consumidor final" si no hay). |
| `cliente_documento` | texto(11) | RNC/cédula del cliente (opcional). |
| `tipo_comprobante` | enum TipoComprobanteFiscal | `31` Crédito fiscal, `32` Consumo, `44` Regímenes especiales, `45` Gubernamental. |
| `e_ncf` | texto(13) | e-NCF asignado a la factura (único). |
| `e_ncf_vence` | fecha | Vencimiento de la secuencia del e-NCF. |
| `subtotal` | decimal | Suma de bases imponibles (sin ITBIS, tras descuento). |
| `descuento` | decimal | Descuento total de las líneas. |
| `itbis` | decimal | ITBIS total. |
| `total` | decimal | Total a pagar. |
| `cambio` | decimal | Efectivo devuelto al cliente. |
| `monto_credito` | decimal | Parte del total que queda a crédito (cuenta por cobrar). |
| `fecha_limite_pago` | fecha | Fecha límite de la parte a crédito. |
| `cotizacion_id` | GUID | FK → cotizaciones: cotización de la que salió (opcional). |
| `promocion_factura_id` | GUID | Promoción por monto de factura aplicada (opcional). |
| `promocion_factura_nombre` | texto(60) | Nombre de esa promoción. |

No lleva campos de auditoría ni sincronización (solo `id`). Clave única: (`terminal_id`, `numero`) y `e_ncf`.

### venta_lineas (LineaVenta)
Renglón de una venta, con la copia de precio/ITBIS y el desglose de descuentos.

| Campo | Tipo | Descripción |
|---|---|---|
| `venta_id` | GUID | FK → ventas: venta a la que pertenece. |
| `orden` | entero | Orden del renglón. |
| `producto_id` | GUID | FK → productos: producto vendido. |
| `codigo` | texto(30) | Código (copia). |
| `descripcion` | texto(200) | Descripción (copia). |
| `unidad_id` | GUID | Unidad vendida. |
| `unidad` | texto(10) | Código de la unidad (copia). |
| `cantidad` | decimal | Cantidad vendida (en la unidad de venta). |
| `cantidad_base` | decimal | Cantidad en unidad base (la que sale del inventario). |
| `precio_unitario` | decimal | Precio de la unidad vendida (con ITBIS). |
| `importe` | decimal | Cantidad × precio, con ITBIS, antes de descuento. |
| `descuento_porcentaje` | decimal | % de descuento manual. |
| `descuento` | decimal | Descuento total del renglón (promoción + manual + factura). |
| `descuento_promocion` | decimal | Descuento en monto de la promoción de línea. |
| `descuento_manual` | decimal | Descuento manual del cajero (sobre el importe ya rebajado). |
| `descuento_factura` | decimal | Parte de este renglón en la promoción por monto de factura. |
| `promocion_id` | GUID | FK → promociones: promoción de línea aplicada (opcional). |
| `promocion_nombre` | texto(60) | Nombre de la promoción (copia). |
| `base_imponible` | decimal | Base sin ITBIS del renglón. |
| `itbis` | decimal | ITBIS del renglón. |
| `tasa_itbis` | enum TasaItbis | Tasa aplicada (`0`/`16`/`18`). |
| `total` | decimal | Importe menos descuento (con ITBIS). |
| `etiqueta` | texto(50) | Escalón de precio aplicado (ej. "Mayorista"). |
| `lista_precio_id` | GUID | FK → listas_precio: lista aplicada (opcional). |
| `autorizado_por` | texto(50) | Supervisor que autorizó el descuento, si hizo falta. |

No lleva campos de auditoría ni sincronización (solo `id`).

### venta_pagos (PagoVenta)
Formas de pago con que se cobró una venta (una venta puede tener varias).

| Campo | Tipo | Descripción |
|---|---|---|
| `venta_id` | GUID | FK → ventas: venta cobrada. |
| `metodo` | texto(20) | `Efectivo`, `Tarjeta`, `Transferencia`, `Cheque` o `Credito`. |
| `monto` | decimal | Lo entregado con ese método (en efectivo puede incluir el cambio). |
| `referencia` | texto(60) | Referencia del pago (opcional). |

No lleva campos de auditoría ni sincronización (solo `id`).

### cotizaciones (Cotizacion)
Cotización (flujo 3.6): no mueve inventario ni usa e-NCF. Guarda los precios cotizados; al cargarla en el POS se puede respetar el precio cotizado (si no venció) o tomar el actual.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | FK → terminales: caja que la hizo. |
| `numero_caja` | entero | Número de la caja. |
| `codigo_caja` | texto(4) | Prefijo "{códigoSucursal}{nºcaja}" del número. |
| `numero` | entero largo | Consecutivo en esa caja. |
| `fecha` | fecha/hora | Fecha de la cotización. |
| `vence_en` | fecha | Fecha de vencimiento. |
| `usuario` | texto(50) | Usuario que la hizo. |
| `cliente_id` | GUID | FK → clientes: cliente (opcional). |
| `cliente_nombre` | texto(150) | Nombre del cliente (copia). |
| `cliente_documento` | texto(11) | RNC/cédula (opcional). |
| `tipo_comprobante` | enum TipoComprobanteFiscal | Tipo de comprobante previsto. |
| `subtotal` | decimal | Base sin ITBIS. |
| `descuento` | decimal | Descuento total. |
| `itbis` | decimal | ITBIS. |
| `total` | decimal | Total cotizado. |
| `estado` | texto(20) | `Vigente`, `Facturada` o `Anulada`. |
| `venta_id` | GUID | FK → ventas: venta generada al facturarla (opcional). |
| `anulada_en` | fecha/hora | Cuándo se anuló (opcional). |
| `anulada_por` | texto(50) | Quién la anuló. |
| `motivo_anulacion` | texto(200) | Motivo de la anulación. |

No lleva campos de auditoría ni sincronización (solo `id`). Clave única: (`numero_caja`, `numero`).

### cotizacion_lineas (LineaCotizacion)
Renglón de una cotización, con el precio y el descuento cotizados.

| Campo | Tipo | Descripción |
|---|---|---|
| `cotizacion_id` | GUID | FK → cotizaciones: cotización a la que pertenece. |
| `orden` | entero | Orden del renglón. |
| `producto_id` | GUID | FK → productos: producto cotizado. |
| `codigo` | texto(30) | Código (copia). |
| `descripcion` | texto(200) | Descripción (copia). |
| `unidad_id` | GUID | Unidad cotizada. |
| `unidad` | texto(10) | Código de la unidad (copia). |
| `cantidad` | decimal | Cantidad en la unidad de venta. |
| `cantidad_base` | decimal | Cantidad en unidad base. |
| `precio_unitario` | decimal | Precio unitario cotizado (con ITBIS). |
| `importe` | decimal | Cantidad × precio, con ITBIS. |
| `descuento_porcentaje` | decimal | % de descuento. |
| `descuento` | decimal | Descuento total del renglón. |
| `descuento_promocion` | decimal | Descuento de promociones con el que se cotizó. |
| `promocion_nombre` | texto(60) | Nombre de la promoción (copia). |
| `total` | decimal | Importe menos descuento. |
| `tasa_itbis` | enum TasaItbis | Tasa de ITBIS (`0`/`16`/`18`). |
| `etiqueta` | texto(50) | Escalón de precio (opcional). |

No lleva campos de auditoría ni sincronización (solo `id`).

---

## Devoluciones y notas de débito

### devoluciones (Devolucion)
Devolución de mercancía (flujo 3.11): emite una nota de crédito E34 que referencia el e-NCF de la venta, la mercancía vuelve al inventario y el cliente recibe el reembolso. Requiere autorización de supervisor y un motivo.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | FK → terminales: caja donde se hizo. |
| `numero_caja` | entero | Número de la caja. |
| `codigo_caja` | texto(4) | Prefijo "{códigoSucursal}{nºcaja}" del número. |
| `turno_id` | GUID | Turno en que se hizo. |
| `numero` | entero largo | Consecutivo en esa caja. |
| `fecha` | fecha/hora | Fecha de la devolución. |
| `usuario` | texto(50) | Usuario que la hizo. |
| `autorizado_por` | texto(50) | Supervisor que la autorizó. |
| `motivo` | texto(200) | Motivo de la devolución. |
| `venta_id` | GUID | FK → ventas: venta devuelta. |
| `numero_venta` | texto(20) | Número legible de la venta. |
| `e_ncf_original` | texto(13) | e-NCF de la venta original. |
| `e_ncf` | texto(13) | e-NCF de la nota de crédito (E34), único. |
| `fecha_venta` | fecha/hora | Fecha de la venta original. |
| `cliente_id` | GUID | FK → clientes: cliente (opcional). |
| `cliente_nombre` | texto(150) | Nombre del cliente (copia). |
| `cliente_documento` | texto(11) | RNC/cédula (opcional). |
| `forma_reembolso` | texto(20) | `Efectivo`, `RebajaCredito` o `MismoMedio` (reverso por tarjeta/transferencia). |
| `codigo_modificacion` | entero | Código de modificación DGII: `1` anula la venta completa, `3` corrige montos (parcial). |
| `subtotal` | decimal | Base sin ITBIS. |
| `itbis` | decimal | ITBIS devuelto. |
| `total` | decimal | Total devuelto. |

No lleva campos de auditoría ni sincronización (solo `id`). Clave única: (`terminal_id`, `numero`) y `e_ncf`.

### devolucion_lineas (LineaDevolucion)
Renglón de una devolución (lo que se devuelve de cada línea de la venta).

| Campo | Tipo | Descripción |
|---|---|---|
| `devolucion_id` | GUID | FK → devoluciones: devolución a la que pertenece. |
| `orden` | entero | Orden del renglón. |
| `linea_venta_id` | GUID | Línea de la venta original que se devuelve. |
| `producto_id` | GUID | FK → productos: producto devuelto. |
| `codigo` | texto(30) | Código (copia). |
| `descripcion` | texto(200) | Descripción (copia). |
| `unidad_id` | GUID | Unidad. |
| `unidad` | texto(10) | Código de la unidad (copia). |
| `cantidad` | decimal | Cantidad devuelta. |
| `cantidad_base` | decimal | Cantidad en unidad base (la que vuelve al inventario). |
| `precio_unitario` | decimal | Precio unitario original. |
| `importe` | decimal | Precio × cantidad. |
| `descuento` | decimal | Descuento proporcional del renglón. |
| `total` | decimal | Monto devuelto del renglón. |
| `tasa_itbis` | enum TasaItbis | Tasa de ITBIS (`0`/`16`/`18`). |

No lleva campos de auditoría ni sincronización (solo `id`).

### notas_debito (NotaDebito)
Nota de débito (E33): aumenta lo que el cliente debe por una venta ya facturada (mora, flete, diferencia de precio). La emite el servidor desde el panel y se carga a la cuenta del cliente.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero largo | Consecutivo (texto ND-000000), único. |
| `venta_id` | GUID | FK → ventas: venta referenciada. |
| `terminal_id` | GUID | Caja de la venta original. |
| `numero_venta` | texto(20) | Número legible de la venta. |
| `e_ncf_original` | texto(13) | e-NCF de la venta original. |
| `fecha_venta` | fecha/hora | Fecha de la venta. |
| `cliente_id` | GUID | FK → clientes: cliente al que se carga. |
| `cliente_nombre` | texto(150) | Nombre del cliente (copia). |
| `cliente_documento` | texto(11) | RNC/cédula (opcional). |
| `fecha` | fecha/hora | Fecha de la nota. |
| `concepto` | texto(80) | Concepto del cargo. |
| `motivo` | texto(90) | Motivo (va en el e-CF). |
| `tasa_itbis` | enum TasaItbis | Tasa de ITBIS (`0`/`16`/`18`). |
| `subtotal` | decimal | Base sin ITBIS. |
| `itbis` | decimal | ITBIS. |
| `total` | decimal | Total (con ITBIS). |
| `e_ncf` | texto(13) | e-NCF de la nota de débito (E33), único. |
| `e_ncf_vence` | fecha | Vencimiento de la secuencia del e-NCF. |
| `usuario` | texto(100) | Usuario que la emitió. |

Incluye además los campos comunes de auditoría.

---

## Despachos (conduces)

### conduces (Conduce)
Conduce de despacho (flujo 3.15): mercancía vendida que el cliente no se llevó. El inventario ya salió al facturar; el conduce controla lo que falta entregar.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | Caja que lo creó. |
| `venta_id` | GUID | FK → ventas: venta de la que proviene. |
| `numero_venta` | texto(20) | Número legible de la venta. |
| `fecha` | fecha/hora | Fecha del conduce. |
| `cliente_nombre` | texto(150) | Nombre del cliente. |
| `destino` | texto(20) | `Almacen` (retira), `Domicilio` u `Obra`. |
| `direccion` | texto(200) | Dirección de entrega (obligatoria si no es en almacén). |
| `contacto` | texto(100) | Persona de contacto (opcional). |
| `telefono` | texto(30) | Teléfono (opcional). |
| `estado` | texto(20) | `Abierto`, `Parcial` o `Cerrado`. |

No lleva campos de auditoría ni sincronización (solo `id`).

### conduce_lineas (LineaConduce)
Renglón del conduce: artículo pendiente de entregar y cuánto ya se entregó.

| Campo | Tipo | Descripción |
|---|---|---|
| `conduce_id` | GUID | FK → conduces: conduce al que pertenece. |
| `linea_venta_id` | GUID | Línea de la venta de origen. |
| `producto_id` | GUID | Producto. |
| `codigo` | texto(30) | Código (copia). |
| `descripcion` | texto(200) | Descripción (copia). |
| `unidad` | texto(10) | Código de la unidad. |
| `cantidad` | decimal | Cantidad a entregar. |
| `entregada` | decimal | Cantidad ya entregada. |

No lleva campos de auditoría ni sincronización (solo `id`).

### conduce_entregas (EntregaConduce)
Cada entrega (total o parcial) de un conduce, firmada por quien recibe. Alimenta el comprobante de entrega.

| Campo | Tipo | Descripción |
|---|---|---|
| `conduce_id` | GUID | FK → conduces: conduce entregado. |
| `secuencia` | entero | Número correlativo de la entrega dentro del conduce (1, 2, 3…). |
| `fecha` | fecha/hora | Fecha de la entrega. |
| `recibido_por` | texto(100) | Nombre de quien recibió. |
| `cedula` | texto(20) | Cédula de quien recibió (opcional). |
| `usuario` | texto(100) | Usuario (del almacén) que la registró. |
| `detalle` | texto(1000) | Detalle de lo entregado (artículos y cantidades). |

No lleva campos de auditoría ni sincronización (solo `id`).

---

## Fiscal / e-CF y secuencias

### comprobantes_fiscales (ComprobanteFiscal)
e-CF firmado por una caja (o emitido por el servidor) y recibido para enviarlo a la DGII (flujo 3.10). El XML nunca se modifica. Si la DGII lo rechaza, el e-NCF no se reutiliza.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | FK → terminales: caja que lo firmó (null si lo emitió el servidor, p. ej. E41/E43). |
| `venta_id` | GUID | Documento de origen (venta, devolución, recepción o gasto). |
| `e_ncf` | texto(13) | e-NCF del comprobante (único). |
| `tipo` | enum TipoComprobanteFiscal | Tipo de e-CF (31, 32, 33, 34, 41, 43, 44, 45…). |
| `es_resumen` | booleano | Factura de consumo < RD$250,000: a la DGII va el resumen (RFCE). |
| `xml` | texto | XML firmado del comprobante. |
| `xml_resumen` | texto | XML del resumen (RFCE), si aplica. |
| `codigo_seguridad` | texto(6) | Código de seguridad del e-CF. |
| `fecha_firma` | fecha/hora | Cuándo se firmó. |
| `monto_total` | decimal | Monto total del comprobante. |
| `rnc_comprador` | texto(11) | RNC/cédula del comprador (opcional). |
| `recibido_en` | fecha/hora | Cuándo lo recibió el servidor. |
| `estado` | texto(30) | Estado fiscal: `PendienteFirma`, `Firmado`, `PendienteEnvio`, `EnProceso`, `Aceptado`, `AceptadoCondicional`, `Rechazado`, `ErrorComunicacion`. |
| `track_id` | texto(100) | TrackId que devuelve la DGII al recibirlo. |
| `mensajes` | texto(2000) | Mensajes de respuesta de la DGII. |
| `intentos` | entero | Reintentos de comunicación. |
| `proximo_intento` | fecha/hora | Cuándo reintentar. |
| `enviado_en` | fecha/hora | Cuándo se envió a la DGII. |
| `resuelto_en` | fecha/hora | Cuándo quedó en estado final. |
| `exportado_en` | fecha/hora | Cuándo se copió al archivo de e-CF en disco (null = aún no archivado). |

No lleva campos de auditoría ni sincronización (solo `id`). Clave única: `e_ncf`.

### configuracion_fiscal (ConfiguracionFiscal)
Datos de la DGII del servidor (una sola fila): ambiente y certificado.

| Campo | Tipo | Descripción |
|---|---|---|
| `ambiente` | texto(20) | Ambiente DGII: `Pruebas` (testecf), `Certificacion` (certecf) o `Produccion` (ecf). |
| `huella_certificado` | texto(64) | Huella (thumbprint) del certificado del servidor en el almacén de Windows. |
| `envio_activo` | booleano | Si está apagado, los e-CF se reciben de las cajas pero no se envían a la DGII. |

Incluye además los campos comunes de auditoría.

### rangos_secuencia (RangoSecuencia)
Rango de secuencias autorizado por la DGII para un tipo de comprobante (pool del servidor). Los números se reparten a las cajas en bloques contiguos y exclusivos.

| Campo | Tipo | Descripción |
|---|---|---|
| `tipo` | enum TipoComprobanteFiscal | Tipo de comprobante del rango. |
| `desde` | entero largo | Primer número del rango. |
| `hasta` | entero largo | Último número del rango. |
| `vencimiento` | fecha | Fecha de vencimiento del rango. |
| `siguiente_libre` | entero largo | Primer número aún no asignado a ninguna caja. |

Incluye además los campos comunes de auditoría. Clave única: (`tipo`, `desde`).

### asignaciones_secuencia (AsignacionSecuencia)
Bloque de secuencias asignado en exclusiva a una caja (flujo 3.12). La caja consume los números sin conexión; el servidor lleva lo confirmado y lo que la caja informa.

| Campo | Tipo | Descripción |
|---|---|---|
| `solicitud_id` | GUID | Id que generó la caja al pedir el bloque (único; evita duplicar en reintentos). En bloques creados a mano desde el panel lo genera el servidor. |
| `rango_id` | GUID | FK → rangos_secuencia: rango del que salió el bloque. |
| `terminal_id` | GUID | FK → terminales: caja a la que se asignó. |
| `tipo` | enum TipoComprobanteFiscal | Tipo de comprobante. |
| `desde` | entero largo | Primer número del bloque. |
| `hasta` | entero largo | Último número del bloque. |
| `vencimiento` | fecha | Vencimiento (heredado del rango). |
| `asignada_en` | fecha/hora | Cuándo se asignó. |
| `estado` | texto(20) | `Inactiva` (creado a mano en el panel, la caja aún no lo recibe; editable o eliminable), `Activa`, `Agotada`, `Congelada` o `Conciliada`. |
| `usadas` | entero largo | Números confirmados (ventas recibidas con e-NCF de este bloque). |
| `ultima_usada` | entero largo | Mayor número confirmado. |
| `ultima_reportada` | entero largo | Último número que la caja dice haber usado (latido). |
| `inciertas` | entero largo | Números que la caja dijo usar pero no llegaron (no se reutilizan). |
| `anular_desde` | entero largo | Inicio del tramo libre a anular ante la DGII. |
| `anular_hasta` | entero largo | Fin del tramo libre a anular. |
| `conciliada_en` | fecha/hora | Cuándo se concilió. |
| `conciliada_por` | texto(100) | Quién concilió. |
| `anulacion_id` | GUID | FK → anulaciones_secuencia: anulación (ANECF) de los números libres. |

Incluye además los campos comunes de auditoría. Clave única: `solicitud_id`.

### parametros_secuencia (ParametroSecuencia)
Cuántos números se asignan por vez y con cuántos restantes la caja pide más, por tipo de comprobante. Sin caja es el valor general; con caja reemplaza al general para esa caja.

| Campo | Tipo | Descripción |
|---|---|---|
| `tipo` | enum TipoComprobanteFiscal | Tipo de comprobante. |
| `terminal_id` | GUID | FK → terminales: caja (null = valor general). |
| `habilitado` | booleano | Si el tipo se asigna a las cajas. |
| `cantidad` | entero | Tamaño de cada asignación. |
| `umbral` | entero | Con esta cantidad restante (o menos) la caja pide otra asignación. |

Incluye además los campos comunes de auditoría. Clave única: (`tipo`, `terminal_id`).

### anulaciones_secuencia (AnulacionSecuencia)
Anulación ante la DGII (ANECF) de un tramo de e-NCF que nunca se usó.

| Campo | Tipo | Descripción |
|---|---|---|
| `tipo` | enum TipoComprobanteFiscal | Tipo de comprobante del tramo. |
| `desde` | entero largo | Primer número a anular. |
| `hasta` | entero largo | Último número a anular. |
| `motivo` | texto(200) | Motivo de la anulación. |
| `asignacion_id` | GUID | FK → asignaciones_secuencia: bloque de origen (opcional). |
| `rango_id` | GUID | FK → rangos_secuencia: rango de origen (opcional). |
| `estado` | texto(30) | `Pendiente`, `Aceptada`, `Rechazada` o `ErrorComunicacion`. |
| `xml` | texto | XML del ANECF enviado. |
| `mensajes` | texto(2000) | Mensajes de la DGII. |
| `intentos` | entero | Reintentos de comunicación. |
| `solicitada_en` | fecha/hora | Cuándo se solicitó. |
| `proximo_intento` | fecha/hora | Cuándo reintentar. |
| `resuelta_en` | fecha/hora | Cuándo quedó resuelta. |

Incluye además los campos comunes de auditoría.

---

## Inventario

### existencias (Existencia)
Saldo confirmado de un producto en un almacén (suma de sus movimientos) y su costo promedio ponderado. Puede quedar negativa (las cajas venden sin conexión).

| Campo | Tipo | Descripción |
|---|---|---|
| `producto_id` | GUID | FK → productos: producto. |
| `almacen_id` | GUID | FK → almacenes: almacén. |
| `cantidad` | decimal | Existencia actual (en unidad base). |
| `costo_promedio` | decimal | Costo promedio ponderado por unidad base. |

Incluye además los campos comunes de auditoría y sincronización. Clave única: (`producto_id`, `almacen_id`).

### movimientos_inventario (MovimientoInventario)
Movimiento de inventario (kárdex): inmutable, nunca se modifica ni se borra (se corrige con otro movimiento).

| Campo | Tipo | Descripción |
|---|---|---|
| `producto_id` | GUID | FK → productos: producto movido. |
| `almacen_id` | GUID | FK → almacenes: almacén. |
| `tipo` | texto(30) | Tipo: `InventarioInicial`, `Compra`, `DevolucionCompra`, `Venta`, `DevolucionVenta`, `AjusteEntrada`, `AjusteSalida`, `TransferenciaSalida`, `TransferenciaEntrada`. |
| `cantidad` | decimal | Cantidad (siempre positiva; el signo lo da el tipo), en unidad base. |
| `costo_unitario` | decimal | Costo por unidad base (el de la compra en entradas con costo; el promedio en salidas). |
| `trae_costo` | booleano | Si la entrada trae su propio costo (mueve el costo promedio). |
| `saldo_despues` | decimal | Existencia del almacén tras aplicar el movimiento. |
| `costo_promedio_despues` | decimal | Costo promedio tras el movimiento. |
| `referencia` | texto(100) | Referencia del origen (documento). |
| `motivo` | texto(300) | Motivo (opcional). |
| `fecha` | fecha/hora | Cuándo ocurrió. |
| `usuario` | texto(100) | Usuario (opcional). |
| `terminal_id` | GUID | Caja que lo originó (opcional). |
| `origen_linea_id` | GUID | Línea de venta/devolución de kit que lo originó (fase 16; null en productos simples). |
| `orden` | entero largo | Secuencia de aplicación (identidad autogenerada), para el orden del kárdex. |

No lleva campos de auditoría ni sincronización (solo `id`).

### conteos_inventario (ConteoInventario)
Conteo físico de un almacén. Al aplicarlo, cada diferencia se convierte en un ajuste de inventario.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero | Consecutivo del conteo (único). |
| `almacen_id` | GUID | FK → almacenes: almacén contado. |
| `descripcion` | texto(200) | Descripción del conteo. |
| `estado` | texto(20) | `Abierto`, `Aplicado` o `Cancelado`. |
| `motivo` | texto(300) | Motivo del ajuste al aplicar (opcional). |
| `aplicado_en` | fecha/hora | Cuándo se aplicó (opcional). |

Incluye además los campos comunes de auditoría.

### conteo_lineas (LineaConteo)
Renglón de un conteo físico (tabla hija de conteos_inventario).

| Campo | Tipo | Descripción |
|---|---|---|
| `conteo_id` | GUID | FK → conteos_inventario: conteo al que pertenece. |
| `producto_id` | GUID | Producto contado. |
| `cantidad_sistema` | decimal | Existencia cuando se creó el conteo (referencia). |
| `cantidad_contada` | decimal | Lo que contó físicamente la persona (opcional hasta contar). |
| `diferencia_aplicada` | decimal | Diferencia aplicada al ajustar (contado − existencia al aplicar). |

No lleva campos de auditoría ni sincronización (solo `id`).

### transferencias (Transferencia)
Traslado de mercancía entre almacenes: sale del origen al enviarse y entra al destino al recibirse.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero | Consecutivo de la transferencia (único). |
| `almacen_origen_id` | GUID | FK → almacenes: almacén de origen. |
| `almacen_destino_id` | GUID | FK → almacenes: almacén de destino. |
| `estado` | texto(20) | `EnTransito`, `Recibida` o `Cancelada`. |
| `enviada_en` | fecha/hora | Cuándo se envió. |
| `recibida_en` | fecha/hora | Cuándo se recibió (opcional). |

Incluye además los campos comunes de auditoría.

### transferencia_lineas (LineaTransferencia)
Renglón de una transferencia (tabla hija de transferencias).

| Campo | Tipo | Descripción |
|---|---|---|
| `transferencia_id` | GUID | FK → transferencias: transferencia a la que pertenece. |
| `producto_id` | GUID | Producto transferido. |
| `cantidad_enviada` | decimal | Cantidad enviada (unidad base). |
| `cantidad_recibida` | decimal | Cantidad recibida (opcional hasta recibir). |
| `costo_unitario` | decimal | Costo con que salió del origen. |

No lleva campos de auditoría ni sincronización (solo `id`).

---

## Turnos y caja

### turnos (Turno)
Turno de un cajero en una caja: desde la apertura con el fondo inicial hasta el cierre con el cuadre. La caja cierra "a ciegas" y el cuadre real lo hace el servidor.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | FK → terminales: caja del turno. |
| `usuario_id` | GUID | Cajero del turno. |
| `usuario` | texto(50) | Nombre de usuario (copia). |
| `nombre_usuario` | texto(150) | Nombre completo del cajero. |
| `numero` | entero largo | Consecutivo del turno dentro de su caja. |
| `codigo_caja` | texto(10) | Código de la caja (sucursal+caja, ej. "0101"). |
| `fondo_inicial` | decimal | Efectivo con que abrió el turno. |
| `abierto_en` | fecha/hora | Cuándo se abrió. |
| `estado` | texto(20) | `Abierto`, `Cerrado` (pendiente de cuadre) o `Cuadrado`. |
| `cerrado_en` | fecha/hora | Cuándo lo cerró el cajero. |
| `cerrado_por` | texto(50) | Quién cerró. |
| `total_vendido` | decimal | Total vendido en el turno. |
| `efectivo_esperado` | decimal | Efectivo que el sistema calculó (no se muestra al cajero en cierre ciego). |
| `efectivo_contado` | decimal | Efectivo que contó la persona autorizada al cuadrar en el servidor. |
| `diferencia` | decimal | Diferencia de efectivo al cuadrar (contado − esperado; negativo = faltante). |
| `motivo_diferencia` | texto(300) | Motivo de la diferencia (si supera la tolerancia). |
| `autorizado_por` | texto(50) | Compatibilidad: autorización del flujo anterior. |
| `cuadrado_por` | texto(50) | Persona autorizada que cuadró en el servidor. |
| `cuadrado_en` | fecha/hora | Cuándo se cuadró. |

No lleva campos de auditoría ni sincronización (solo `id`).

### turno_cuadre_metodos (CuadreMetodo)
Cuadre de cada forma de pago del turno (tabla hija de turnos). El crédito no se cuadra.

| Campo | Tipo | Descripción |
|---|---|---|
| `turno_id` | GUID | FK → turnos: turno. |
| `metodo` | texto(20) | Forma de pago (Efectivo, Tarjeta, Transferencia, Cheque). |
| `esperado` | decimal | Lo que el sistema registró para ese método. |
| `declarado` | decimal | Lo que el cajero declaró al cerrar (ciego). |
| `contado` | decimal | Lo que contó la persona autorizada al cuadrar. |
| `diferencia` | decimal | Contado − esperado (negativo = faltante). |

No lleva campos de auditoría ni sincronización (solo `id`).

### turno_denominaciones (DenominacionContada)
Billetes o monedas contados al cerrar el turno (tabla hija de turnos).

| Campo | Tipo | Descripción |
|---|---|---|
| `turno_id` | GUID | FK → turnos: turno. |
| `valor` | decimal | Valor de la denominación (ej. 1000, 500…). |
| `cantidad` | entero | Cuántas unidades de esa denominación se contaron. |

No lleva campos de auditoría ni sincronización (solo `id`).

### movimientos_caja (MovimientoCaja)
Entrada, salida o retiro de efectivo durante un turno.

| Campo | Tipo | Descripción |
|---|---|---|
| `turno_id` | GUID | FK → turnos: turno en que ocurre. |
| `terminal_id` | GUID | Caja. |
| `tipo` | texto(20) | `Entrada`, `Salida`, `Retiro` (a bóveda) o `PagoSuplidor`. |
| `monto` | decimal | Monto del movimiento. |
| `motivo` | texto(300) | Motivo. |
| `suplidor_id` | GUID | FK → suplidores: suplidor pagado (solo en PagoSuplidor). |
| `usuario` | texto(50) | Usuario que lo registró. |
| `autorizado_por` | texto(50) | Quién autorizó (opcional). |
| `fecha` | fecha/hora | Cuándo ocurrió. |

No lleva campos de auditoría ni sincronización (solo `id`).

---

## Terminales y registro

### terminales (Terminal)
Caja registrada. El `id` es el UUID que genera la propia caja al registrarse.

| Campo | Tipo | Descripción |
|---|---|---|
| `numero` | entero | Número único de la caja en toda la empresa (único). |
| `numero_en_sucursal` | entero | Número de la caja dentro de su sucursal (encabeza el número de factura). |
| `sucursal_id` | GUID | FK → sucursales: sucursal a la que pertenece. |
| `nombre_equipo` | texto(100) | Nombre del equipo (PC). |
| `version_app` | texto(30) | Versión de la app de caja. |
| `hash_secreto` | texto(100) | Hash del secreto que la caja usa para autenticarse. |
| `estado` | texto(20) | `Activa` o `DadaDeBaja`. |
| `modo_pos` | texto(20) | Modo del POS: `Clasico` (búsqueda) o `Tactil` (cuadrícula con imágenes); por defecto `Clasico`. |
| `registrada_en` | fecha/hora | Cuándo se registró. |
| `ultima_conexion` | fecha/hora | Última vez que se conectó. |
| `ultima_sincronizacion` | fecha/hora | Última sincronización completa. |
| `operaciones_pendientes` | entero | Operaciones pendientes de enviar (informado por la caja). |
| `desfase_reloj_segundos` | entero | Diferencia del reloj de la caja respecto al servidor. |
| `disco_libre_mb` | entero largo | Espacio libre en disco informado por la caja. |
| `ultima_secuencia` | entero largo | Último consecutivo de operación recibido de la caja (outbox). |
| `hay_hueco_secuencia` | booleano | Llegó una operación salteada: puede faltar algo de esa caja. |

Incluye además los campos comunes de auditoría. Clave única: `numero`.

### codigos_registro (CodigoRegistro)
Código de un solo uso que el administrador entrega para registrar una caja nueva.

| Campo | Tipo | Descripción |
|---|---|---|
| `codigo` | texto(9) | Código de registro (formato XXXX-XXXX, sin caracteres ambiguos); único. |
| `sucursal_id` | GUID | FK → sucursales: sucursal a la que quedará asociada la caja. |
| `creado_en` | fecha/hora | Cuándo se generó. |
| `expira_en` | fecha/hora | Cuándo caduca. |
| `usado_en` | fecha/hora | Cuándo se usó (null si sigue libre). |
| `terminal_id` | GUID | Caja que lo usó (opcional). |

No lleva los campos comunes de auditoría/sincronización; sus únicos campos son los de arriba más `id`.

---

## Seguridad (usuarios, roles y permisos)

### usuarios (Usuario)
Usuario del sistema (del panel y de las cajas). Se replica a las cajas para iniciar sesión sin conexión.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre_usuario` | texto(50) | Usuario de acceso (en minúsculas, único). |
| `nombre_completo` | texto(150) | Nombre completo de la persona. |
| `hash_contrasena` | texto(300) | Hash de la contraseña. |
| `hash_pin` | texto(300) | Hash del PIN para autorizar operaciones (opcional). |
| `rol_id` | GUID | FK → roles: rol con sus permisos. |
| `descuento_maximo` | decimal | Tope de descuento del usuario en % (null/0 = sin tope propio). |
| `activo` | booleano | Si el usuario está activo. |

Incluye además los campos comunes de auditoría y sincronización. Clave única: `nombre_usuario`.

### roles (Rol)
Rol con su conjunto de permisos (Administrador, Supervisor, Cajero, Almacén, Soporte…). Se replica a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(80) | Nombre del rol (único entre los vigentes). |
| `descripcion` | texto(250) | Descripción (opcional). |
| `es_sistema` | booleano | Rol del sistema (no se le puede cambiar el nombre). |
| `permisos` | texto[] (arreglo) | Lista de claves de permiso concedidas (ej. `caja.vender`). |

Incluye además los campos comunes de auditoría y sincronización.

---

## Empresa, sucursales y almacenes

### empresas (Empresa)
Empresa dueña de la instalación (una sola fila). Incluye los parámetros de operación que bajan a todas las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `nombre` | texto(200) | Razón social. |
| `rnc` | texto(11) | RNC (9 dígitos) o cédula (11), sin guiones. |
| `nombre_comercial` | texto(200) | Nombre comercial (opcional). |
| `direccion` | texto(300) | Dirección (opcional). |
| `telefono` | texto(30) | Teléfono (opcional). |
| `correo` | texto(150) | Correo (opcional). |
| `tolerancia_cierre` | decimal | Diferencia de efectivo aceptada al cerrar sin autorización. |
| `permitir_existencia_negativa` | booleano | Si es falso, la caja no cobra una venta que deja existencia negativa. |
| `precio_incluye_itbis` | booleano | Si los precios cargados ya incluyen ITBIS (se desglosa hacia adentro) o se suma al vender. |
| `mostrar_esperado_cierre` | booleano | Si la pantalla de cierre muestra el efectivo esperado al cajero (por defecto falso: cierre ciego). |

Incluye además los campos comunes de auditoría.

### sucursales (Sucursal)
Sucursal de la empresa. Su código de 2 dígitos encabeza el número de factura (01 → 0101-000001).

| Campo | Tipo | Descripción |
|---|---|---|
| `codigo` | texto(2) | Código de la sucursal (01–99); encabeza el número de factura. |
| `nombre` | texto(150) | Nombre de la sucursal. |
| `direccion` | texto(300) | Dirección (opcional). |
| `telefono` | texto(30) | Teléfono propio (si vacío, se usa el de la empresa). |
| `correo` | texto(150) | Correo propio (si vacío, se usa el de la empresa). |
| `activa` | booleano | Si está activa. |

Incluye además los campos comunes de auditoría y sincronización.

### almacenes (Almacen)
Almacén de una sucursal donde se lleva el inventario. Se replica a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `sucursal_id` | GUID | FK → sucursales: sucursal a la que pertenece. |
| `nombre` | texto(150) | Nombre del almacén. |
| `es_principal` | booleano | Si es el almacén principal de la sucursal. |

Incluye además los campos comunes de auditoría y sincronización.

---

## Documentos (comentarios y políticas impresas)

### comentarios_documento (ComentarioDocumento)
Observación editable de un documento concreto: texto libre que se escribe en el panel y sale impreso. Es una nota interna (no forma parte del XML del e-CF). Se replica a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `tipo` | enum TipoDocumento | A qué tipo pertenece: `1` Venta, `2` NotaCrédito, `3` Cotización, `4` Conduce, `5` EntregaConduce, `6` Abono, `7` NotaDébito, `8` NotaCréditoSuplidor, `9` NotaDébitoSuplidor. |
| `documento_id` | GUID | Id del documento comentado. |
| `secuencia` | entero | Secuencia (para las entregas de un conduce; 0 en el resto). |
| `texto` | texto(500) | Texto de la observación. |

Incluye además los campos comunes de auditoría y sincronización. Clave única: (`tipo`, `documento_id`, `secuencia`).

### politicas_documento (PoliticaDocumento)
Política fija de la empresa por tipo de documento (ej. "No se aceptan devoluciones después de 30 días"). Sale impresa en TODOS los documentos de ese tipo. Se replica a las cajas.

| Campo | Tipo | Descripción |
|---|---|---|
| `tipo` | enum TipoDocumento | Tipo de documento al que aplica (único por tipo). |
| `texto` | texto(1000) | Texto de la política. |

Incluye además los campos comunes de auditoría y sincronización. Clave única: `tipo`.

---

## Sincronización

### operaciones_recibidas (OperacionRecibida)
Inbox del servidor: cada operación recibida de una caja (con el `id` que generó la caja), para no procesarla dos veces si se reenvía.

| Campo | Tipo | Descripción |
|---|---|---|
| `terminal_id` | GUID | FK → terminales: caja que la envió. |
| `secuencia` | entero largo | Consecutivo de la operación en el outbox de la caja. |
| `tipo` | texto(30) | Tipo de operación: `TurnoAbierto`, `Venta`, `MovimientoCaja`, `TurnoCerrado`, `Abono`, `Cotizacion`, `Devolucion`, `Conduce`, `CotizacionAnulada`, `ClienteNuevo`. |
| `entidad_id` | GUID | Id de la entidad creada por la operación. |
| `fecha_operacion` | fecha/hora | Cuándo ocurrió en la caja. |
| `recibida_en` | fecha/hora | Cuándo la recibió el servidor. |
| `estado` | texto(20) | `Procesada` o `Rechazada`. |
| `error` | texto(500) | Mensaje de error si fue rechazada. |
| `error_tecnico` | booleano | Si la apartó un error técnico (no una regla de negocio): se puede reprocesar. |
| `datos` | JSON (jsonb) | La operación tal como llegó (solo en las apartadas por error técnico). |
| `reprocesada_en` | fecha/hora | Cuándo se reprocesó (opcional). |
| `reprocesada_por` | texto(100) | Quién la reprocesó. |

No lleva campos de auditoría ni sincronización (solo `id`).

---

## Auditoría

### registros_auditoria (RegistroAuditoria)
Pista de auditoría: quién hizo qué, cuándo, desde dónde y qué valores cambiaron. Nunca se modifica ni se borra.

| Campo | Tipo | Descripción |
|---|---|---|
| `fecha` | fecha/hora | Cuándo ocurrió la operación. |
| `usuario` | texto(100) | Usuario que la hizo (opcional). |
| `terminal_id` | GUID | Caja desde la que se hizo (opcional). |
| `operacion` | texto(20) | `Crear`, `Modificar` o `Eliminar`. |
| `entidad` | texto(100) | Nombre de la entidad afectada. |
| `entidad_id` | GUID | Id de la fila afectada (opcional). |
| `valores_anteriores` | JSON (jsonb) | Valores antes del cambio. |
| `valores_nuevos` | JSON (jsonb) | Valores después del cambio. |
| `motivo` | texto(500) | Motivo del cambio (opcional). |

No lleva campos de auditoría ni sincronización (solo `id`).

---

## Respaldos

### configuracion_respaldo (ConfiguracionRespaldo)
Respaldo automático de la base del servidor (flujo 3.23): un `pg_dump` diario a la hora indicada, copiado a una segunda carpeta y conservado los días indicados.

| Campo | Tipo | Descripción |
|---|---|---|
| `activo` | booleano | Si el respaldo automático está activo. |
| `hora` | hora | Hora dominicana a partir de la cual se hace el respaldo del día. |
| `carpeta_principal` | texto(260) | Carpeta del respaldo (vacía = ruta por defecto en ProgramData). |
| `carpeta_secundaria` | texto(260) | Copia en otro disco/unidad de red/USB (recomendada). |
| `dias_retencion` | entero | Días que se conservan los respaldos (1–365). |
| `ultimo_intento` | fecha/hora | Último intento de respaldo. |
| `ultimo_exitoso` | fecha/hora | Último respaldo exitoso. |
| `ultimo_archivo` | texto(260) | Ruta del último archivo generado. |
| `ultimo_error` | texto(1000) | Último error (si falló). |

Incluye además los campos comunes de auditoría.

---

## Correo

### configuracion_correo (ConfiguracionCorreo)
Servidor SMTP con el que el servidor de ConPOS envía las facturas en PDF (una sola fila). La contraseña se guarda protegida, nunca en claro.

| Campo | Tipo | Descripción |
|---|---|---|
| `servidor` | texto(150) | Host del servidor SMTP. |
| `puerto` | entero | Puerto SMTP (por defecto 587). |
| `usar_ssl` | booleano | Si usa SSL/TLS. |
| `usuario` | texto(150) | Usuario de autenticación SMTP. |
| `contrasena_protegida` | texto(1000) | Contraseña cifrada (nunca en claro). |
| `remitente` | texto(150) | Correo del remitente. |
| `nombre_remitente` | texto(100) | Nombre que se muestra como remitente. |

Incluye además los campos comunes de auditoría.


---

## Base de datos de la caja (SQLite)

Cada caja (terminal de punto de venta) de ConPOS tiene su propia base **SQLite** en el equipo. La caja trabaja **offline-first**: vende, cobra, cotiza, devuelve y maneja turnos sin conexión, y luego **sincroniza con el servidor** (envía sus operaciones y recibe el catálogo y los saldos actualizados). El esquema sale del `CajaDbContextModelSnapshot`.

**Convenciones de almacenamiento** (SQLite no tiene `decimal`, `bool` ni fecha nativos; ver ADR 0004):
- **Dinero y cantidades (`decimal`)** se guardan como **entero (`INTEGER`) escalado por 10.000** (4 decimales exactos): el valor real es `columna / 10000`. Permite sumar y ordenar en SQL sin perder precisión. En este documento se marcan como `decimal (entero escalado)`.
- **Fechas y horas (`DateTimeOffset`)** se guardan como **entero (`INTEGER`) con los ticks UTC** (`DateTimeOffset.UtcTicks`), ordenable y exacto. ConPOS siempre usa UTC. Se marcan como `fecha (ticks UTC)`.
- **`DateOnly` y `TimeOnly`** (vencimientos, horarios de promociones) se guardan como **`TEXT`**.
- **Booleanos** se guardan como `INTEGER` (0/1); **GUID** como `TEXT`; **enums** como `INTEGER` (el valor del enum).

### Campos comunes

Para no repetirlos en cada tabla, estos campos aparecen en muchas entidades con el mismo significado:

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. En las entidades que nacen en la caja es un UUID que ella genera; en las replicadas es el mismo Id que tienen en el servidor. |
| `ChangeVersion` | entero | **Solo en entidades replicadas del servidor.** Número de versión que el servidor sube en cada cambio de la entidad. La caja hace **pull incremental**: por cada tipo de entidad guarda en `cursores_sincronizacion` la última versión traída y pide solo lo que tiene versión mayor. |
| `Eliminado` | booleano | **Borrado lógico (tombstone)** en entidades replicadas. El servidor nunca borra físicamente: marca `Eliminado = 1` y sube la versión, y así la caja también "borra" el registro en el siguiente pull. |
| `CreadoEn` | fecha (ticks UTC) | Auditoría: cuándo se creó. |
| `CreadoPor` | texto | Auditoría: usuario que la creó. |
| `ModificadoEn` | fecha (ticks UTC), opcional | Auditoría: última modificación (null si nunca se modificó). |
| `ModificadoPor` | texto, opcional | Auditoría: usuario de la última modificación. |

Las tablas de **ventas, pagos, turnos, cotizaciones, devoluciones, conduces y abonos** son documentos inmutables que nacen en la caja: **no** llevan `ChangeVersion`/`Eliminado` ni los campos de auditoría (se corrigen con otro documento, p. ej. una nota de crédito).

---

## Sincronización y cola de salida

Tablas propias de la caja; no existen en el servidor. Son el corazón del modelo offline-first.

### operaciones_pendientes (OperacionPendiente)

**Outbox (cola de salida):** cada operación que el servidor debe recibir. Se escribe en la **misma transacción** que la operación de negocio y se envía al sincronizar.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria (UUID v7). |
| `Secuencia` | entero | Consecutivo por caja, **único**, para que el servidor detecte huecos (operaciones faltantes). |
| `Tipo` | texto(30) | Qué operación es: `TurnoAbierto`, `Venta`, `MovimientoCaja`, `TurnoCerrado`, `Abono`, `Cotizacion`, `Devolucion`, `Conduce`, `CotizacionAnulada`, `ClienteNuevo`. |
| `EntidadId` | GUID (texto) | Id del documento de negocio al que se refiere (p. ej. la venta). |
| `Fecha` | fecha (ticks UTC) | Cuándo se encoló. |
| `Enviada` | booleano | Ya la recibió el servidor. Indexada para buscar las pendientes. |
| `EnviadaEn` | fecha (ticks UTC), opcional | Cuándo se confirmó el envío. |
| `Rechazada` | booleano | El servidor la rechazó por una regla de negocio: no se reintenta y se muestra en la pantalla de Estado. |
| `Error` | texto(500), opcional | Último error de envío o motivo del rechazo. |

### cursores_sincronizacion (CursorSincronizacion)

**Estado del pull incremental:** hasta qué versión del servidor tiene la caja cada tipo de entidad replicada.

| Campo | Tipo | Descripción |
|---|---|---|
| `Entidad` | texto(40) | **Clave primaria.** Nombre del tipo replicado (productos, clientes, promociones, etc.). |
| `Version` | entero | Última `ChangeVersion` recibida de ese tipo; en el próximo pull se pide solo lo mayor. |
| `ActualizadoEn` | fecha (ticks UTC) | Cuándo se hizo el último pull de ese tipo. |

---

## Configuración local

### configuracion (ConfiguracionLocal)

**Datos de registro de la caja. Una sola fila** (`Id` siempre = 1).

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | entero | Clave primaria; constante = 1 (fila única). |
| `TerminalId` | GUID (texto) | Id de esta caja (el UUID que generó al registrarse). |
| `NumeroCaja` | entero | Número de la caja dentro de su sucursal (cada sucursal tiene su Caja 1). |
| `CodigoCaja` | texto(4) | Prefijo del número de factura: código de sucursal + número de caja (ej. `0101`). |
| `EmpresaNombre` | texto(200) | Razón social de la empresa. |
| `EmpresaRnc` | texto(11) | RNC de la empresa. |
| `SucursalId` | GUID (texto) | Sucursal a la que pertenece la caja. |
| `SucursalNombre` | texto(150) | Nombre de la sucursal. |
| `EmpresaDireccion` / `EmpresaTelefono` / `EmpresaCorreo` | texto, opcional | Datos de la empresa para la representación impresa. |
| `SucursalDireccion` / `SucursalTelefono` / `SucursalCorreo` | texto, opcional | Datos de la sucursal para la representación impresa. |
| `AlmacenId` | GUID (texto) | Almacén principal de la sucursal: de aquí descuenta la caja lo que vende. |
| `ModoPos` | enum `ModoPos` (entero) | Modo del POS (lo fija el panel): `Clasico` (1, búsqueda) o `Tactil` (2, cuadrícula con imágenes). |
| `AmbienteDgii` | enum `AmbienteDgii` (entero) | Ambiente DGII del servidor (define el enlace del QR): `Pruebas` (1), `Certificacion` (2), `Produccion` (3). |
| `UrlServidor` | texto(300) | URL del servidor con el que sincroniza. |
| `SecretoProtegido` | BLOB | Secreto de la caja cifrado con **DPAPI** (nunca en texto plano); autentica la caja ante el servidor. |
| `RegistradaEn` | fecha (ticks UTC) | Cuándo se registró la caja. |
| `RestauradaEn` | fecha (ticks UTC), opcional | Si la base se restauró desde un respaldo: no se emiten comprobantes hasta resincronizar con el servidor. |
| `UltimaVentaServidor` | entero | Último consecutivo de venta que el servidor confirmó de esta caja: nunca se numera por debajo (protege tras una restauración). |
| `UltimoAbonoServidor` | entero | Igual para abonos (recibos de ingreso). |
| `UltimaCotizacionServidor` | entero | Igual para cotizaciones. |
| `UltimaDevolucionServidor` | entero | Igual para devoluciones (notas de crédito). |

### parametros (ParametrosLocales)

**Parámetros de operación de la caja. Una sola fila** (`Id` siempre = 1). Algunos los fija solo el servidor.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | entero | Clave primaria; constante = 1 (fila única). |
| `FormatoPredeterminado` | enum `FormatoImpresion` (entero) | Cómo se entrega el comprobante: `Termica80` (1) o `NoImprimir` (3, guarda PDF). |
| `ImpresoraTermica` | texto(200), opcional | Nombre de la impresora térmica de Windows. |
| `ColumnasTicket` | entero | Ancho del ticket en columnas. |
| `AbrirGaveta` | booleano | Si abre la gaveta de efectivo al cobrar. |
| `CarpetaPdf` | texto(400), opcional | Carpeta donde se guardan los PDF cuando no se imprime. |
| `ToleranciaCierre` | decimal (entero escalado) | Diferencia de efectivo tolerada al cuadrar (la fija el servidor). |
| `FondoSugerido` | decimal (entero escalado) | Fondo inicial propuesto al abrir turno. |
| `CertificadoHuella` | texto, opcional | Huella (thumbprint) del certificado de Windows con el que la caja firma los e-CF. |
| `VigenciaCotizacionDias` | entero | Días de validez de las cotizaciones (por defecto 15). |
| `TopeCreditoSinConexion` | decimal (entero escalado) | Venta a crédito sin conexión por encima de este monto requiere PIN de supervisor (por defecto 20.000). |
| `PermitirExistenciaNegativa` | booleano | Lo fija el servidor: si es falso, no se cobra una venta que dejaría existencia negativa. |
| `PrecioIncluyeItbis` | booleano | Lo fija el servidor: si es falso, el precio es base (sin ITBIS) y el ITBIS se suma al vender. |
| `MostrarEsperadoCierre` | booleano | Lo fija el servidor: si es verdadero, la pantalla de cierre muestra el efectivo esperado al cajero (cierre **no** ciego). |
| `ParametrosServidorEn` | fecha (ticks UTC), opcional | Cuándo llegaron del servidor la tolerancia, la existencia negativa, etc. Desde entonces esos valores solo los cambia el servidor. |
| `DesfaseRelojSegundos` | real (double), opcional | Último desfase medido del reloj de la caja respecto al servidor, en segundos. |
| `DesfaseMedidoEn` | fecha (ticks UTC), opcional | Cuándo se midió ese desfase. |

---

## Catálogo replicado

Entidades maestras que administra el servidor y **se replican a la caja** (pull incremental). Todas llevan los campos comunes de sincronización y auditoría.

### productos (Producto)

Producto que se vende. Guarda una copia local para vender sin conexión.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Codigo` | texto(30) | Código interno (indexado). |
| `CodigoBarras` | texto(50), opcional | Código de barras principal (indexado). |
| `Nombre` | texto(200) | Nombre (indexado). |
| `Descripcion` | texto, opcional | Descripción larga. |
| `CategoriaId` | GUID (texto) | FK a `categorias`. |
| `MarcaId` | GUID (texto), opcional | FK a `marcas`. |
| `UnidadBaseId` | GUID (texto) | FK a `unidades`: unidad en la que se lleva el inventario. |
| `TasaItbis` | enum `TasaItbis` (entero) | Tasa de ITBIS: `Exento` (0), `Reducida` (16), `General` (18). |
| `StockMinimo` | decimal (entero escalado) | Nivel mínimo de existencia para alertas. |
| `Activo` | booleano | Si está disponible para vender. |
| `EsKit` | booleano | Si es un kit (fase 16): no tiene existencia propia; su inventario son sus componentes. |

Incluye además los campos comunes.

### producto_codigos_barras (CodigoBarrasAlterno)

Códigos de barras adicionales de un mismo producto (misma unidad base e inventario). Hasta 20 por producto.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `ProductoId` | GUID (texto) | FK a `productos` (cascada; indexado). |
| `Codigo` | texto(50) | Código de barras alterno (indexado). |

Incluye además los campos comunes.

### producto_conversiones (ConversionUnidad)

Conversión de una presentación a la unidad base (ej. 1 CAJA = 50 UND).

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `ProductoId` | GUID (texto) | FK a `productos` (cascada; indexado). |
| `UnidadId` | GUID (texto) | FK a `unidades`: la presentación. |
| `Factor` | decimal (entero escalado) | Cuántas unidades base contiene esa presentación (> 0). |
| `CodigoBarras` | texto, opcional | Código de barras propio de esa presentación (indexado). |

Incluye además los campos comunes.

### producto_precios (PrecioProducto)

Escalón de precio: en una lista, desde cierta cantidad, cada unidad base cuesta tanto (con ITBIS).

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `ProductoId` | GUID (texto) | FK a `productos` (cascada; indexado). |
| `ListaPrecioId` | GUID (texto) | FK a `listas_precio`. |
| `CantidadMinima` | decimal (entero escalado) | Desde cuántas unidades base aplica este precio (0 = precio base). |
| `Precio` | decimal (entero escalado) | Precio por unidad base (con ITBIS; > 0). |
| `Etiqueta` | texto, opcional | Nombre del escalón (ej. "Mayorista"). |

Incluye además los campos comunes.

### producto_componentes (ComponenteKit)

Componente de un kit: cuántas unidades base del componente lleva una unidad del kit (fase 16).

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `KitId` | GUID (texto) | FK a `productos`: el kit (cascada; indexado). |
| `ComponenteId` | GUID (texto) | Producto componente. |
| `Cantidad` | decimal (entero escalado) | Unidades base del componente por cada unidad base del kit (> 0). |

Incluye además los campos comunes.

### producto_imagenes (ProductoImagen)

Imagen del producto para el POS táctil. Una por producto; `ChangeVersion` propia (baja solo cuando se gestiona). El contenido **no** se audita.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `ProductoId` | GUID (texto) | FK a `productos` (indexado). |
| `Datos` | BLOB | Bytes de la imagen (redimensionada a ~400px; tope 200 KB). |
| `ContentType` | texto(30) | Tipo MIME: `image/jpeg`, `image/png` o `image/webp`. |
| `Ancho` | entero | Ancho en píxeles. |
| `Alto` | entero | Alto en píxeles. |

Incluye además los campos comunes (sin auditoría: es `INoAuditable`; sí lleva `ChangeVersion`/`Eliminado`).

### categorias (Categoria)

Categoría del producto.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto | Nombre de la categoría. |
| `Activa` | booleano | Si está activa. |

Incluye además los campos comunes.

### marcas (Marca)

Marca del producto.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto | Nombre de la marca. |
| `Activa` | booleano | Si está activa. |

Incluye además los campos comunes.

### unidades (Unidad)

Unidad de medida (UND, M, LB, CAJA...).

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Codigo` | texto(10) | Código corto (solo letras y números). |
| `Nombre` | texto(50) | Nombre de la unidad. |
| `PermiteDecimales` | booleano | Si no permite, solo se vende en enteros. |
| `Activa` | booleano | Si está activa. |

Incluye además los campos comunes.

### listas_precio (ListaPrecio)

Lista de precios. La predeterminada ("Detalle") aplica a todos; otra (ej. "Mayorista") se asigna a clientes concretos.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto | Nombre de la lista. |
| `EsPredeterminada` | booleano | Si es la lista por defecto (no se puede desactivar). |
| `Activa` | booleano | Si está activa. |

Incluye además los campos comunes.

### motivos_devolucion (MotivoDevolucion)

Catálogo de motivos que el cajero elige al devolver.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto(100) | Texto del motivo. |
| `Activo` | booleano | Si aparece en la lista. |

Incluye además los campos comunes.

### promociones (Promocion)

Promoción que la caja aplica sola al vender, también sin conexión. Las colecciones (reglas, listas, sucursales) se guardan como **JSON en texto**.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto(60) | Nombre que sale en la línea y el ticket. |
| `Tipo` | enum `TipoPromocion` (entero) | `PrecioEspecial` (1), `Porcentaje` (2), `LleveNPagueM` (3), `SegundaUnidad` (4), `Paquete` (5), `MontoFactura` (6). |
| `Desde` | fecha (texto, DateOnly) | Inicio de vigencia. |
| `Hasta` | fecha (texto, DateOnly), opcional | Fin de vigencia (null = sin fin). |
| `DiasSemana` | entero | Máscara de bits de días: bit 0 = domingo … bit 6 = sábado (127 = todos). |
| `HoraDesde` / `HoraHasta` | hora (texto, TimeOnly), opcional | Franja horaria (puede cruzar medianoche). |
| `ListasPrecio` | texto (JSON) | Ids de listas a las que aplica; vacío = solo la predeterminada. |
| `Sucursales` | texto (JSON) | Ids de sucursales donde aplica; vacío = todas. |
| `Prioridad` | entero | Prioridad (0-100) para resolver promociones concurrentes. |
| `TopePorVenta` | decimal (entero escalado), opcional | Máximo de unidades/paquetes beneficiados por venta (null = sin tope). |
| `Porcentaje` | decimal (entero escalado), opcional | % de descuento (tipos Porcentaje, SegundaUnidad, MontoFactura). |
| `LleveN` | entero, opcional | N en "lleve N, pague M" o la n-ésima unidad en SegundaUnidad. |
| `PagueM` | entero, opcional | M en "lleve N, pague M". |
| `PrecioPaquete` | decimal (entero escalado), opcional | Precio fijo del paquete (tipo Paquete). |
| `MontoMinimo` | decimal (entero escalado), opcional | Mínimo de factura para la promoción por monto de factura. |
| `DescuentoMonto` | decimal (entero escalado), opcional | Descuento en monto fijo (MontoFactura, alternativa al porcentaje). |
| `Reglas` | texto (JSON) | A qué productos, categorías o marcas aplica (con exclusiones, precio o cantidad por regla). |
| `Activa` | booleano | Si está activa (indexada). |

Incluye además los campos comunes.

### suplidores (Suplidor)

Copia reducida del suplidor (solo nombre y documento) para pagarle en efectivo desde la caja.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto(150) | Nombre del suplidor (indexado). |
| `Documento` | texto(11), opcional | RNC o cédula. |
| `Correo` / `Telefono` / `Direccion` | texto, opcional | Contacto. |
| `DiasCredito` | entero | Plazo de crédito del suplidor. |
| `Informal` | booleano | Si es informal (la empresa le emite comprobante de compras E41). |
| `Activo` | booleano | Si está activo. |

Incluye además los campos comunes.

---

## Seguridad

### usuarios (Usuario)

Usuario que opera la caja. Se replica del servidor.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `NombreUsuario` | texto(50) | Login normalizado (indexado). |
| `NombreCompleto` | texto(150) | Nombre a mostrar. |
| `HashContrasena` | texto | Hash de la contraseña (nunca en texto plano). |
| `HashPin` | texto, opcional | Hash del PIN para autorizaciones rápidas (descuentos, etc.). |
| `RolId` | GUID (texto) | FK a `roles`. |
| `Activo` | booleano | Si puede iniciar sesión. |
| `DescuentoMaximo` | decimal (entero escalado, precisión 5,2), opcional | Tope de descuento del usuario en %; null = sin tope propio. |

Incluye además los campos comunes.

### roles (Rol)

Rol con su conjunto de permisos.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto(80) | Nombre del rol (Administrador, Supervisor, Cajero, Almacén, Soporte...). |
| `Descripcion` | texto, opcional | Descripción. |
| `EsSistema` | booleano | Rol del sistema: conserva su nombre. |
| `permisos` | texto (JSON) | Colección de permisos del rol (columna `permisos`, campo `_permisos`). |

Incluye además los campos comunes.

---

## Ventas y pagos

Documentos que nacen en la caja (inmutables; sin sincronización/auditoría, se corrigen con una devolución).

### ventas (Venta)

Venta hecha en la caja. Guarda copia de precio, descripción e ITBIS de cada línea.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TerminalId` | GUID (texto) | Caja que la emitió (único junto con `Numero`; indexado). |
| `NumeroCaja` | entero | Número de la caja. |
| `CodigoCaja` | texto(4), opcional | Prefijo del número de factura (ej. `0101`). |
| `TurnoId` | GUID (texto) | FK a `turnos` (indexado). |
| `Numero` | entero | Consecutivo de la venta en la caja (sin huecos). |
| `Fecha` | fecha (ticks UTC) | Fecha/hora de la venta (indexada). |
| `UsuarioId` | GUID (texto) | Usuario que vendió. |
| `Usuario` | texto(50) | Nombre del usuario. |
| `ClienteNombre` | texto(150) | Nombre del cliente ("Consumidor final" si no hay). |
| `ClienteDocumento` | texto(11), opcional | RNC/cédula del cliente. |
| `ClienteId` | GUID (texto), opcional | FK a `clientes` (obligatorio si es a crédito; indexado). |
| `TipoComprobante` | enum `TipoComprobanteFiscal` (entero) | E31 crédito fiscal, E32 consumo, E44 regímenes especiales, E45 gubernamental. |
| `MontoCredito` | decimal (entero escalado) | Parte del total que queda a crédito. |
| `FechaLimitePago` | fecha (texto, DateOnly), opcional | Vencimiento de la parte a crédito. |
| `CotizacionId` | GUID (texto), opcional | Cotización de la que salió. |
| `ENcf` | texto(13), opcional | e-NCF asignado (único; indexado). |
| `ENcfVence` | fecha (texto, DateOnly), opcional | Vencimiento de la secuencia del e-NCF. |
| `PromocionFacturaId` | GUID (texto), opcional | Promoción por monto de factura aplicada. |
| `PromocionFacturaNombre` | texto, opcional | Nombre de esa promoción. |
| `Subtotal` | decimal (entero escalado) | Suma de bases imponibles (sin ITBIS, tras descuento). |
| `Descuento` | decimal (entero escalado) | Descuento total. |
| `Itbis` | decimal (entero escalado) | ITBIS total. |
| `Total` | decimal (entero escalado) | Total a pagar (con ITBIS). |
| `Cambio` | decimal (entero escalado) | Efectivo devuelto al cliente. |

### venta_lineas (LineaVenta)

Renglón de una venta.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `VentaId` | GUID (texto) | FK a `ventas` (cascada; indexado). |
| `Orden` | entero | Orden del renglón. |
| `ProductoId` | GUID (texto) | Producto vendido. |
| `Codigo` | texto(30) | Código del producto (copia). |
| `Descripcion` | texto(200) | Descripción (copia). |
| `UnidadId` | GUID (texto) | Unidad vendida. |
| `Unidad` | texto(10) | Código de la unidad (copia). |
| `Cantidad` | decimal (entero escalado) | Cantidad en la unidad vendida. |
| `CantidadBase` | decimal (entero escalado) | Cantidad en unidad base (la que sale del inventario). |
| `PrecioUnitario` | decimal (entero escalado) | Precio de la unidad vendida (con ITBIS). |
| `Importe` | decimal (entero escalado) | Cantidad × precio, con ITBIS, antes del descuento. |
| `DescuentoPorcentaje` | decimal (entero escalado) | % de descuento manual. |
| `Descuento` | decimal (entero escalado) | Descuento total (promoción + manual + factura). |
| `DescuentoPromocion` | decimal (entero escalado) | Descuento de promoción de línea, en monto. |
| `PromocionId` | GUID (texto), opcional | Promoción de línea aplicada. |
| `PromocionNombre` | texto, opcional | Nombre de la promoción. |
| `DescuentoManual` | decimal (entero escalado) | Descuento manual del cajero (sobre el importe ya rebajado). |
| `DescuentoFactura` | decimal (entero escalado) | Parte de la línea en la promoción por monto de factura. |
| `Total` | decimal (entero escalado) | Importe menos descuento, con ITBIS. |
| `BaseImponible` | decimal (entero escalado) | Base sin ITBIS de la línea. |
| `Itbis` | decimal (entero escalado) | ITBIS de la línea. |
| `TasaItbis` | enum `TasaItbis` (entero) | Tasa aplicada (0/16/18). |
| `Etiqueta` | texto(50), opcional | Escalón de precio aplicado (ej. "Mayorista"). |
| `ListaPrecioId` | GUID (texto), opcional | Lista de precios usada. |
| `AutorizadoPor` | texto(50), opcional | Supervisor que autorizó el descuento. |

### venta_pagos (PagoVenta)

Formas de pago de una venta.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `VentaId` | GUID (texto) | FK a `ventas` (cascada; indexado). |
| `Metodo` | enum `MetodoPago` (entero) | `Efectivo` (1), `Tarjeta` (2), `Transferencia` (3), `Cheque` (4), `Credito` (5). |
| `Monto` | decimal (entero escalado) | Entregado con ese método (en efectivo puede incluir el cambio). |
| `Referencia` | texto(60), opcional | Referencia (voucher, transferencia...). |

### cotizaciones (Cotizacion)

Cotización (no mueve inventario ni usa e-NCF). Guarda los precios cotizados.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TerminalId` | GUID (texto) | Caja que la emitió. |
| `NumeroCaja` | entero | Número de la caja. |
| `CodigoCaja` | texto(4), opcional | Prefijo del número (ej. `0101`). |
| `Numero` | entero | Consecutivo (único; indexado). |
| `Fecha` | fecha (ticks UTC) | Fecha de la cotización. |
| `VenceEn` | fecha (texto, DateOnly) | Vencimiento de la cotización. |
| `Usuario` | texto(50) | Usuario que cotizó. |
| `ClienteId` | GUID (texto), opcional | Cliente. |
| `ClienteNombre` | texto(150) | Nombre del cliente. |
| `ClienteDocumento` | texto(11), opcional | RNC/cédula. |
| `TipoComprobante` | enum `TipoComprobanteFiscal` (entero) | Tipo que se propone al facturar. |
| `Subtotal` / `Descuento` / `Itbis` / `Total` | decimal (entero escalado) | Montos de la cotización. |
| `Estado` | enum `EstadoCotizacion` (entero) | `Vigente` (1), `Facturada` (2), `Anulada` (3). |
| `VentaId` | GUID (texto), opcional | Venta en que se facturó. |
| `AnuladaEn` | fecha (ticks UTC), opcional | Cuándo se anuló. |
| `AnuladaPor` | texto(50), opcional | Quién anuló. |
| `MotivoAnulacion` | texto(200), opcional | Motivo de la anulación. |

### cotizacion_lineas (LineaCotizacion)

Renglón de una cotización.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `CotizacionId` | GUID (texto) | FK a `cotizaciones` (cascada; indexado). |
| `Orden` | entero | Orden del renglón. |
| `ProductoId` | GUID (texto) | Producto cotizado. |
| `Codigo` | texto(30) | Código (copia). |
| `Descripcion` | texto(200) | Descripción (copia). |
| `UnidadId` | GUID (texto) | Unidad. |
| `Unidad` | texto(10) | Código de la unidad. |
| `Cantidad` | decimal (entero escalado) | Cantidad cotizada. |
| `CantidadBase` | decimal (entero escalado) | Cantidad en unidad base. |
| `PrecioUnitario` | decimal (entero escalado) | Precio cotizado (con ITBIS). |
| `Importe` | decimal (entero escalado) | Cantidad × precio. |
| `DescuentoPorcentaje` | decimal (entero escalado) | % de descuento. |
| `DescuentoPromocion` | decimal (entero escalado) | Descuento de promoción cotizado (se respeta al facturar). |
| `PromocionNombre` | texto, opcional | Nombre de la promoción. |
| `Descuento` | decimal (entero escalado) | Descuento total. |
| `Total` | decimal (entero escalado) | Importe menos descuento. |
| `TasaItbis` | enum `TasaItbis` (entero) | Tasa aplicada. |
| `Etiqueta` | texto(50), opcional | Escalón de precio. |

### ventas_suspendidas (VentaSuspendidaModelo)

Venta en curso que el cajero dejó en espera. **Solo en esta caja; no se sincroniza.**

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Fecha` | fecha (ticks UTC) | Cuándo se suspendió. |
| `Usuario` | texto(50) | Cajero que la suspendió. |
| `Cliente` | texto(150) | Cliente de la venta en curso. |
| `Total` | decimal (entero escalado) | Total provisional. |
| `Articulos` | entero | Cantidad de renglones. |
| `Nota` | texto(100), opcional | Nota para identificarla. |
| `Datos` | texto (JSON) | Estado completo del carrito serializado, para restaurarlo. |

---

## Fiscal / comprobantes locales

### comprobantes_fiscales (ComprobanteLocal)

**e-CF firmado en la caja** (venta E31/E32/E44/E45 o nota de crédito E34). La caja lo firma, lo sube al servidor y guarda el último estado DGII que el servidor le informó. El XML firmado **nunca** se modifica.

| Campo | Tipo | Descripción |
|---|---|---|
| `VentaId` | GUID (texto) | **Clave primaria.** Id del documento: la venta o, en nota de crédito, la devolución. |
| `ENcf` | texto(13) | e-NCF del comprobante (único; indexado). |
| `Tipo` | enum `TipoComprobanteFiscal` (entero) | Tipo del comprobante (31/32/33/34/41/43/44/45/46/47). |
| `Estado` | enum `EstadoFiscal` (entero) | `PendienteFirma` (1), `Firmado` (2), `PendienteEnvio` (3), `EnProceso` (4), `Aceptado` (5), `AceptadoCondicional` (6), `Rechazado` (7), `ErrorComunicacion` (8). Indexado. |
| `EsResumen` | booleano | Factura de consumo < RD$250.000: a la DGII va el resumen (RFCE). |
| `Xml` | texto, opcional | XML firmado del e-CF. |
| `XmlResumen` | texto, opcional | XML del resumen (RFCE) cuando `EsResumen`. |
| `CodigoSeguridad` | texto(6), opcional | Código de seguridad para el QR. |
| `FechaFirma` | fecha (ticks UTC), opcional | Cuándo se firmó. |
| `Mensajes` | texto(2000), opcional | Último error de firma/subida o mensajes de la DGII. |
| `IntentosFirma` | entero | Reintentos de firma. |
| `MontoTotal` | decimal (entero escalado) | Total, para el enlace del QR sin recargar el documento. |
| `RncComprador` | texto, opcional | RNC/cédula del comprador (para el QR). |
| `FechaEmision` | fecha (texto, DateOnly), opcional | Fecha de emisión (para el QR). |
| `ActualizadoEn` | fecha (ticks UTC) | Última actualización del registro. |

### secuencias_ncf (SecuenciaLocal)

**Bloque de e-NCF asignado a la caja por el servidor.** La caja es dueña del consumo: cada venta toma `Siguiente` y lo avanza en la misma transacción. El servidor nunca lo retrocede.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria: Id de la asignación en el servidor. |
| `Tipo` | enum `TipoComprobanteFiscal` (entero) | Tipo de comprobante del bloque (indexado junto con `Vencimiento`). |
| `Desde` | entero | Primer número del tramo. |
| `Hasta` | entero | Último número del tramo. |
| `Siguiente` | entero | Próximo número a usar. |
| `Vencimiento` | fecha (texto, DateOnly) | Vencimiento de la secuencia (indexado). |
| `RecibidaEn` | fecha (ticks UTC) | Cuándo la asignó el servidor. |

---

## Devoluciones

### devoluciones (Devolucion)

Devolución de mercancía: emite una nota de crédito E34 que referencia el e-NCF de la venta. La mercancía vuelve al inventario. Requiere supervisor y motivo.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TerminalId` | GUID (texto) | Caja que la emitió (indexado). |
| `NumeroCaja` | entero | Número de la caja. |
| `CodigoCaja` | texto(4), opcional | Prefijo del número (ej. `0101`). |
| `TurnoId` | GUID (texto) | FK a `turnos` (indexado). |
| `Numero` | entero | Consecutivo (único; indexado). |
| `Fecha` | fecha (ticks UTC) | Fecha de la devolución. |
| `Usuario` | texto(50) | Usuario que la hizo. |
| `AutorizadoPor` | texto(50) | Supervisor que autorizó. |
| `Motivo` | texto(200) | Motivo de la devolución. |
| `VentaId` | GUID (texto) | Venta devuelta (indexado). |
| `NumeroVenta` | texto(20) | Número de la venta original. |
| `ENcfOriginal` | texto(13) | e-NCF de la venta original. |
| `FechaVenta` | fecha (ticks UTC) | Fecha de la venta original. |
| `ClienteId` | GUID (texto), opcional | Cliente. |
| `ClienteNombre` | texto(150) | Nombre del cliente. |
| `ClienteDocumento` | texto(11), opcional | RNC/cédula. |
| `FormaReembolso` | enum `FormaReembolso` (entero) | `Efectivo` (1), `RebajaCredito` (2), `MismoMedio` (3). |
| `ENcf` | texto(13), opcional | e-NCF de la nota de crédito E34 (único; indexado). |
| `CodigoModificacion` | entero | 1 = anula la venta completa; 3 = corrige montos (parcial). |
| `Subtotal` / `Itbis` / `Total` | decimal (entero escalado) | Montos de la nota de crédito. |

### devolucion_lineas (LineaDevolucion)

Renglón de una devolución.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `DevolucionId` | GUID (texto) | FK a `devoluciones` (cascada; indexado). |
| `Orden` | entero | Orden del renglón. |
| `LineaVentaId` | GUID (texto) | Línea de la venta que se devuelve (indexado). |
| `ProductoId` | GUID (texto) | Producto. |
| `Codigo` | texto(30) | Código (copia). |
| `Descripcion` | texto(200) | Descripción (copia). |
| `UnidadId` | GUID (texto) | Unidad. |
| `Unidad` | texto(10) | Código de la unidad. |
| `Cantidad` | decimal (entero escalado) | Cantidad devuelta. |
| `CantidadBase` | decimal (entero escalado) | Cantidad en unidad base (la que vuelve al inventario). |
| `PrecioUnitario` | decimal (entero escalado) | Precio unitario (copia). |
| `Importe` | decimal (entero escalado) | Precio × cantidad. |
| `Descuento` | decimal (entero escalado) | Descuento proporcional. |
| `Total` | decimal (entero escalado) | Total devuelto (con ITBIS). |
| `TasaItbis` | enum `TasaItbis` (entero) | Tasa aplicada. |

---

## Inventario local

Tablas propias de la caja para controlar existencias sin conexión.

### existencias_conocidas (ExistenciaConocida)

Última existencia **confirmada por el servidor** para un producto en el almacén de la caja.

| Campo | Tipo | Descripción |
|---|---|---|
| `ProductoId` | GUID (texto) | **Clave primaria compuesta** con `AlmacenId`. Producto. |
| `AlmacenId` | GUID (texto) | **Clave primaria compuesta.** Almacén. |
| `CantidadServidor` | decimal (entero escalado) | Existencia que informó el servidor. |
| `VersionServidor` | entero | Versión del servidor de esa existencia (para el pull incremental). |
| `ActualizadaEn` | fecha (ticks UTC) | Cuándo se actualizó. |

> La existencia que la caja muestra = `CantidadServidor` menos los `movimientos_inventario` locales aún no sincronizados.

### movimientos_inventario (MovimientoInventarioLocal)

Movimiento hecho en esta caja (típicamente una venta o devolución). Pendiente hasta que el servidor lo confirme.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria (determinística en kits, para no duplicar al reenviar). |
| `ProductoId` | GUID (texto) | Producto (indexado junto con `AlmacenId` y `Sincronizado`). |
| `AlmacenId` | GUID (texto) | Almacén. |
| `Tipo` | enum `TipoMovimiento` (texto) | `Venta`, `DevolucionVenta`, etc. (se guarda como texto de hasta 30). |
| `Cantidad` | decimal (entero escalado) | Cantidad movida (en unidad base). |
| `Referencia` | texto(100) | Documento de origen (ej. número de factura). |
| `Usuario` | texto, opcional | Usuario que lo generó. |
| `Fecha` | fecha (ticks UTC) | Cuándo ocurrió. |
| `Sincronizado` | booleano | Si el servidor ya lo confirmó. |
| `SincronizadoEn` | fecha (ticks UTC), opcional | Cuándo se confirmó. |
| `OrigenLineaId` | GUID (texto), opcional | Línea de kit que originó el movimiento del componente (indexado); null en productos simples. |

---

## Clientes y crédito

### clientes (Cliente)

Cliente replicado del servidor. El crédito y el saldo los mantiene el servidor y llegan a la caja.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Nombre` | texto(150) | Nombre (indexado). |
| `Documento` | texto(11), opcional | RNC o cédula, sin guiones (indexado; único entre clientes). |
| `Telefono` / `Correo` / `Direccion` | texto, opcional | Contacto. |
| `TipoComprobante` | enum `TipoComprobanteFiscal` (entero) | Comprobante propuesto al venderle (E31/E32/E44/E45). |
| `ListaPrecioId` | GUID (texto), opcional | Lista de precios propia (null = la predeterminada). |
| `Activo` | booleano | Si está activo. |
| `CreditoHabilitado` | booleano | Si puede comprar a crédito. |
| `LimiteCredito` | decimal (entero escalado) | Límite de crédito. |
| `DiasCredito` | entero | Plazo de las facturas a crédito. |
| `Saldo` | decimal (entero escalado) | Lo que debe (según el servidor). |
| `SaldoAFavor` | decimal (entero escalado) | Pagos de más que se descuentan de su próxima deuda. |

Incluye además los campos comunes.

### cuentas_cobrar (CuentaPorCobrar)

Factura a crédito pendiente de cobro. La crea el servidor y la replica a la caja, que la muestra al registrar abonos.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria (es el Id de la venta/nota de débito que la originó). |
| `ClienteId` | GUID (texto) | FK a `clientes` (indexado junto con `Estado`). |
| `TerminalId` | GUID (texto) | Caja de origen. |
| `NumeroVenta` | texto(20) | Número de la venta a crédito. |
| `ENcf` | texto(13), opcional | e-NCF de la venta. |
| `Fecha` | fecha (ticks UTC) | Fecha de la factura. |
| `Vencimiento` | fecha (texto, DateOnly) | Fecha de vencimiento. |
| `Monto` | decimal (entero escalado) | Monto original a crédito. |
| `Saldo` | decimal (entero escalado) | Saldo pendiente (baja con abonos y devoluciones). |
| `Estado` | enum `EstadoCuentaPorCobrar` (entero) | `Pendiente` (1), `Saldada` (2). |

Incluye además los campos comunes.

### abonos (Abono)

Abono de un cliente a sus facturas a crédito, cobrado en la caja. Genera un recibo de ingreso (no es un e-CF).

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `ClienteId` | GUID (texto) | FK a `clientes` (indexado). |
| `ClienteNombre` | texto(150) | Nombre del cliente. |
| `CodigoCaja` | texto(4), opcional | Prefijo del número de recibo (ej. `0101`). |
| `Fecha` | fecha (ticks UTC) | Fecha del abono. |
| `Metodo` | enum `MetodoPago` (entero) | Forma de pago (no admite crédito). |
| `Monto` | decimal (entero escalado) | Monto abonado. |
| `Numero` | entero | Consecutivo del recibo (único; indexado). |
| `NumeroCaja` | entero | Número de la caja. |
| `Referencia` | texto(60), opcional | Referencia del pago. |
| `SinAplicar` | decimal (entero escalado) | Parte del abono no aplicada a facturas (queda como saldo a favor). |
| `TerminalId` | GUID (texto) | Caja de origen. |
| `TurnoId` | GUID (texto) | FK a `turnos` (indexado). |
| `Usuario` | texto(50) | Usuario que lo cobró. |

### abono_aplicaciones (AplicacionAbono)

A qué facturas se aplicó el abono.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `AbonoId` | GUID (texto) | FK a `abonos` (cascada; indexado). |
| `CuentaId` | GUID (texto) | Cuenta por cobrar a la que se aplicó (indexado). |
| `Monto` | decimal (entero escalado) | Monto aplicado a esa cuenta. |

---

## Turnos y caja

### turnos (Turno)

Turno de un cajero: desde la apertura con fondo inicial hasta el cierre. La caja cierra **a ciegas** (sin ver lo esperado); el cuadre real se hace en el servidor. Una caja tiene a lo sumo un turno abierto.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TerminalId` | GUID (texto) | Caja (índice único filtrado `IX_turnos_abierto` cuando `Estado = 1`: solo un turno abierto por caja). |
| `UsuarioId` | GUID (texto) | Usuario del turno. |
| `Usuario` | texto(50) | Login del usuario. |
| `NombreUsuario` | texto(150) | Nombre a mostrar. |
| `FondoInicial` | decimal (entero escalado) | Efectivo con que se abrió. |
| `AbiertoEn` | fecha (ticks UTC) | Apertura (indexado). |
| `Estado` | enum `EstadoTurno` (entero) | `Abierto` (1), `Cerrado` (2, pendiente de cuadre), `Cuadrado` (3). |
| `Numero` | entero | Consecutivo del turno dentro de la caja (0 en turnos antiguos). |
| `CodigoCaja` | texto(10), opcional | Código de la caja (ej. `0101`). |
| `CerradoEn` | fecha (ticks UTC), opcional | Cierre del cajero. |
| `CerradoPor` | texto(50), opcional | Quién cerró. |
| `EfectivoEsperado` | decimal (entero escalado), opcional | Efectivo que el sistema esperaba (se guarda, no se muestra al cajero en el cierre ciego). |
| `EfectivoContado` | decimal (entero escalado), opcional | Efectivo que contó la persona autorizada al cuadrar en el servidor. |
| `Diferencia` | decimal (entero escalado), opcional | Contado − esperado (negativo = faltante). Se fija al cuadrar. |
| `MotivoDiferencia` | texto(300), opcional | Motivo si la diferencia supera la tolerancia. |
| `AutorizadoPor` | texto(50), opcional | Autorización del flujo anterior (compatibilidad). |
| `TotalVendido` | decimal (entero escalado), opcional | Total vendido en el turno. |
| `CuadradoPor` | texto(50), opcional | Persona que cuadró en el servidor. |
| `CuadradoEn` | fecha (ticks UTC), opcional | Cuándo se cuadró. |

### turno_cuadre_metodos (CuadreMetodo)

Cuadre por forma de pago del turno (entidad hija de `turnos`). El crédito no se cuadra.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TurnoId` | GUID (texto) | FK a `turnos` (dueño; indexado). |
| `Metodo` | enum `MetodoPago` (entero) | Forma de pago cuadrada. |
| `Esperado` | decimal (entero escalado) | Lo que el sistema registró (ventas + abonos; en efectivo con fondo y movimientos). |
| `Declarado` | decimal (entero escalado) | Lo que el cajero declaró al cerrar (ciego). |
| `Contado` | decimal (entero escalado), opcional | Lo que contó la persona autorizada al cuadrar en el servidor. |
| `Diferencia` | decimal (entero escalado), opcional | Contado − esperado. Se fija al cuadrar. |

### turno_denominaciones (DenominacionContada)

Billetes y monedas contados al cerrar (entidad hija de `turnos`).

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TurnoId` | GUID (texto) | FK a `turnos` (dueño; indexado). |
| `Valor` | decimal (entero escalado) | Valor de la denominación (2000, 1000, 500...). |
| `Cantidad` | entero | Cuántas unidades de esa denominación se contaron. |

### movimientos_caja (MovimientoCaja)

Entrada, salida, retiro o pago a suplidor de efectivo durante el turno.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TurnoId` | GUID (texto) | FK a `turnos` (restringido; indexado). |
| `TerminalId` | GUID (texto) | Caja. |
| `SuplidorId` | GUID (texto), opcional | Suplidor del pago (solo en `PagoSuplidor`; indexado). |
| `Tipo` | enum `TipoMovimientoCaja` (entero) | `Entrada` (1), `Salida` (2), `Retiro` (3), `PagoSuplidor` (4). |
| `Monto` | decimal (entero escalado) | Monto del movimiento (> 0). |
| `Motivo` | texto(300) | Motivo o descripción. |
| `Usuario` | texto(50) | Quién lo hizo. |
| `AutorizadoPor` | texto(50), opcional | Supervisor que autorizó. |
| `Fecha` | fecha (ticks UTC) | Cuándo ocurrió. |

---

## Despachos

### conduces (Conduce)

Conduce de despacho: mercancía vendida que el cliente no se llevó. El inventario ya salió al facturar; el conduce controla lo que falta entregar.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `TerminalId` | GUID (texto) | Caja. |
| `VentaId` | GUID (texto) | Venta de origen (indexado). |
| `NumeroVenta` | texto(20) | Número de la venta. |
| `Fecha` | fecha (ticks UTC) | Fecha del conduce. |
| `ClienteNombre` | texto(150) | Cliente. |
| `Destino` | enum `DestinoConduce` (entero) | `Almacen` (1, retira en almacén), `Domicilio` (2), `Obra` (3). |
| `Direccion` | texto(200), opcional | Dirección de entrega. |
| `Contacto` | texto(100), opcional | Persona de contacto. |
| `Telefono` | texto(30), opcional | Teléfono. |
| `Estado` | enum `EstadoConduce` (entero) | `Abierto` (1), `Parcial` (2), `Cerrado` (3). |

### conduce_lineas (LineaConduce)

Renglón del conduce: qué y cuánto hay que entregar.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `ConduceId` | GUID (texto) | FK a `conduces` (cascada; indexado). |
| `LineaVentaId` | GUID (texto) | Línea de la venta de origen. |
| `ProductoId` | GUID (texto) | Producto. |
| `Codigo` | texto(30) | Código (copia). |
| `Descripcion` | texto(200) | Descripción (copia). |
| `Unidad` | texto(10) | Unidad. |
| `Cantidad` | decimal (entero escalado) | Cantidad a entregar. |
| `Entregada` | decimal (entero escalado) | Cantidad ya entregada. |

### conduce_entregas (EntregaConduce)

Cada entrega (total o parcial) de un conduce, firmable por quien recibe.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `ConduceId` | GUID (texto) | FK a `conduces` (cascada; indexado). |
| `Fecha` | fecha (ticks UTC) | Fecha de la entrega. |
| `RecibidoPor` | texto | Nombre de quien recibió. |
| `Detalle` | texto | Detalle de lo entregado (artículos y cantidades). |
| `Usuario` | texto | Usuario que registró la entrega. |

> Nota: el modelo de dominio también guarda `Secuencia` (número de entrega correlativo) y `Cedula` de quien recibe; el snapshot refleja las columnas `Fecha`, `RecibidoPor`, `Detalle` y `Usuario`.

---

## Documentos

### politicas_documento (PoliticaDocumento)

Texto fijo de la empresa por tipo de documento (ej. "No se aceptan devoluciones después de 30 días"). Se replica a la caja y se imprime en todos los documentos de ese tipo. **No** va en el XML del e-CF.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Tipo` | enum `TipoDocumento` (entero) | Único (indexado): `Venta` (1), `NotaCredito` (2), `Cotizacion` (3), `Conduce` (4), `EntregaConduce` (5), `Abono` (6), `NotaDebito` (7), `NotaCreditoSuplidor` (8), `NotaDebitoSuplidor` (9). |
| `Texto` | texto(1000) | Texto de la política (vacío = no se imprime nada). |

Incluye además los campos comunes.

---

## Auditoría

### registros_auditoria (RegistroAuditoria)

Quién hizo qué, cuándo, desde qué caja y qué valores cambiaron. Nunca se modifica ni se borra.

| Campo | Tipo | Descripción |
|---|---|---|
| `Id` | GUID (texto) | Clave primaria. |
| `Fecha` | fecha (ticks UTC) | Cuándo ocurrió (indexado). |
| `Usuario` | texto, opcional | Usuario que hizo la operación. |
| `TerminalId` | GUID (texto), opcional | Caja desde donde se hizo. |
| `Operacion` | texto(40) | Acción: `Crear`, `Modificar`, `Eliminar`... |
| `Entidad` | texto(100) | Nombre de la entidad afectada. |
| `EntidadId` | GUID (texto), opcional | Id del registro afectado. |
| `ValoresAnteriores` | texto (JSON), opcional | Estado previo. |
| `ValoresNuevos` | texto (JSON), opcional | Estado nuevo. |
| `Motivo` | texto, opcional | Motivo de la operación. |
