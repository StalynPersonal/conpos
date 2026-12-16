# ADR 0014 — Reportes, exportación a Excel/PDF y formatos 606/607

**Estado:** aceptada (fase 12)

## Dónde se consulta cada reporte (flujo 3.22)
- **Servidor (`/admin/reportes`)**: datos **consolidados** de todas las cajas.
- **Caja (`/reportes`)**: datos **locales**; funciona sin conexión. Cada reporte dice "Solo esta caja (Caja N)" y cuántas
  operaciones faltan por enviar. La caja no conoce costos, así que sus reportes no muestran márgenes.
- Permiso: `admin.reportes` ("Reportes") en ambos lados. Lo tienen el Administrador y el Supervisor; el Cajero no.

## Modelo común
- Proyecto nuevo **`ConPOS.Comun.Reportes`** (solo depende de Dominio), usado por el servidor y la caja.
- `DocumentoReporte` = título, empresa, período, avisos y secciones (tablas con columnas tipadas: texto, entero, cantidad,
  moneda, porcentaje, fecha). La misma estructura se ve en pantalla y se exporta. Así un reporte se escribe una sola vez.

## Exportación sin librerías de terceros
- **Excel (.xlsx)**: Office Open XML escrito con `ZipArchive`. Una hoja por sección; números y fechas como valores
  reales (se pueden sumar y filtrar), encabezado en negrita, totales con formato.
- **PDF**: escritor propio (PDF 1.4). Usa Helvetica (fuente estándar, no se incrusta) con WinAnsi para acentos, ñ, ½ y ¾.
  Las tablas se paginan solas, repiten el encabezado y ponen "Página X de N". Con más de 6 columnas la hoja va apaisada.
  Las columnas de texto se achican y se recortan con "..." si no caben.
- **Por qué:** librerías como QuestPDF o ClosedXML tienen licencias que se complican en un producto que se vende, y la
  impresora virtual de Windows falla según cómo se lance el proceso. Lo que necesitamos son tablas, y eso cabe en ~400 líneas
  con pruebas.
- En el panel la descarga es un GET con la cookie de sesión (`/reportes/exportar`, `/reportes/dgii/{606|607}`). La caja
  guarda el archivo en `<carpeta PDF>/Reportes` (por defecto `Documentos\ConPOS\Reportes`) y lo puede abrir.

## Costo, ganancia y margen
- El costo de cada línea vendida es el del **movimiento de inventario** de esa línea en el servidor (mismo Id): el costo
  promedio vigente cuando se aplicó la venta. Las devoluciones restan su propio costo.
- Venta neta = base imponible (sin ITBIS, después del descuento) − devoluciones. Margen = ganancia / venta neta.
- **Detalle vs. mayor**: desde esta fase cada línea de venta guarda la **lista de precios aplicada** (`ListaPrecioId`, en la
  caja, en la sincronización y en el servidor). Las ventas anteriores salen como "Sin dato".

## Avisos de datos incompletos
- Un reporte consolidado advierte cada caja activa con operaciones pendientes, que nunca sincronizó, o que no sincroniza hace
  más de 1 hora y antes del final del período: "Faltan datos de Caja 2 (última sincronización: hace 3 h; 5 operaciones pendientes)".

## Reportes incluidos
- **Ventas:** por período (día/mes), por producto, márgenes por categoría, por cajero, por caja, detalle vs. mayor, por forma
  de pago (efectivo neto del cambio) con las devoluciones por forma de reembolso.
- **Compras:** por suplidor y detalle de recepciones.
- **Inventario:** valorizado al costo promedio (por almacén), stock mínimo/reposición y existencias negativas, movimientos por tipo.
- **Caja:** cierres con esperado, contado y diferencia.
- **Finanzas:** cuentas por cobrar (antigüedad), cuentas por pagar, gastos por categoría.
- **Fiscal:** e-CF por tipo y estado ante la DGII. **Sistema:** sincronización por caja.

## Formatos 606 y 607
- Texto separado por barras como lo genera la herramienta de la DGII: encabezado `606|RNC|AAAAMM|cantidad` y 23 campos por
  comprobante; montos con punto y 2 decimales; fechas AAAAMMDD.
- **606** (compras y gastos del mes con comprobante, por fecha del comprobante):
  - Recepciones con NCF del suplidor o con E41. El E41 lleva el ITBIS retenido, el tipo de retención de ISR 03 ("otras rentas")
    y el monto retenido.
  - Gastos con NCF del proveedor o con E43. En el E43 va el RNC de la propia empresa.
  - Recepciones = bienes; gastos = servicios, salvo el tipo 9 (costo de venta).
  - Forma de pago: contado o método del gasto; crédito = 04.
  - Fuera del 606: sin comprobante, o gastos por clasificar.
- **607** (ventas del mes): cada e-CF con base, ITBIS y cobro por forma de pago (efectivo neto del cambio), y cada nota de
  crédito E34 con su e-NCF modificado.
- **608** no se genera: con e-CF las secuencias no usadas se anulan con el ANECF (fase 8/9).

## Pendiente / verificar con la DGII
- Orden y códigos vigentes de los formatos 606 y 607 (tipo de retención para informales, RNC en el E43, bienes vs. servicios).
- ~~Si los emisores electrónicos siguen obligados a enviar el 607~~ Revisado el 16/12/2026: con facturación 100 %
  electrónica no se envían el 607 ni el 608; el panel lo ofrece como "607 (opcional)". Columnas del 606 y 607 confirmadas.
- Reportes con gráficos y filtros por sucursal (cuando haya conectividad entre sucursales).
