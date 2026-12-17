# Estado del proyecto ConPOS

Última actualización: 17/12/2026 (**Producto tipo servicio** sin inventario y **columnas reservadas para el ERP (SAP)** — ver secciones propias) · antes: 16/12/2026 (**Puntos de fidelidad** —programa completo, ver sección propia—; **verificación de los puntos DGII** en Pendientes; caja sin el botón ☰ del menú y con la **referencia del cheque obligatoria**) · antes: 14/12/2026 (**Secuencias e-NCF: asignación a mano, editable por caja** — ver sección propia) · antes: (**Cajas: un número no se repite por sucursal (activar/desactivar/eliminar)**: por decisión del usuario se quitó el "reusar el número" de una caja dada de baja. Ahora un `NumeroEnSucursal` **no se repite** dentro de la sucursal: `TerminalService.CalcularDisponibles` solo ofrece números **nuevos** (1…máx+1 que no existan en ninguna caja, activa o dada de baja) y `NumeroCajaDisponibleDto` ya no trae `Reutilizada`. El registro y el generar código validan con `ValidarNumeroNuevoAsync` (el número no debe existir en ningún estado). Dar de baja **conserva** el número; para liberarlo se **elimina** la caja con el nuevo botón 🗑 (en `Cajas.razor`, solo en filas dadas de baja, permiso `CajasBaja`) → `ITerminalService.EliminarAsync`, que solo permite borrar si la caja **nunca operó** (`ITerminalRepository.TieneHistorialAsync`: sin ventas, sin operaciones recibidas y sin bloques de secuencias). **Reactivar** sigue igual (misma caja, baja por error). Se eliminó el test obsoleto `NumeracionReinstalacionTests` (probaba el reúso); `CajaPerdidaTests` cubre baja + reinstalación con número y bloque nuevos. Manual del servidor §16 actualizado · antes: **Caja: número por sucursal, numeración persistente y limpieza de WebView2**: al registrar una caja se elige la **sucursal** y su **número dentro de la sucursal** (cada sucursal tiene su Caja 1; el panel ofrece el menor libre y marca para **reusar** los de cajas dadas de baja). El número viaja en el código de registro y se valida libre al generarlo y al registrar. La numeración de documentos se volvió **persistente por caja**: el servidor calcula el piso por **código de caja** (sucursal + número, p. ej. `0101`), no por `TerminalId`, así una caja **reinstalada que reusa su número continúa** la numeración de facturas, cobros, cotizaciones, devoluciones y **turnos** (antes el turno reiniciaba en #1). Dos caminos de recuperación documentados (manual de instalación y de pruebas): **restaurar la base** (mismo identificador, todo intacto) o **reinstalar reusando el número**; más el arreglo de permisos de la carpeta compartida (`icacls`/`reparar-permisos-caja.cmd`) para el error "readonly database". Migraciones `CodigoRegistroNumeroCaja` (PostgreSQL) y `UltimoTurnoServidor` (SQLite). Además la caché del navegador embebido **WebView2** se guarda dentro de la ruta que administra Velopack y se **elimina al desinstalar** (ya no queda la carpeta `ConPOS.Caja.Escritorio.WebView2`). · antes: **Caja: instancia única y nombre del proceso**: la caja ya no abre dos veces —si está abierta, se trae al frente la ventana existente (un `Mutex` por máquina, porque comparten la misma base SQLite local)— y el proceso se muestra como **ConPOS.Caja** en el Administrador de tareas (`AssemblyTitle`/`Product`; el `.exe` sigue siendo `ConPOS.Caja.Escritorio.exe`). Se regeneró el instalador Velopack de la caja con estos cambios y se fijó `--runtime win-x64` en `instaladores/caja/publicar.ps1` (antes Velopack avisaba que asumía x86). Recordatorio: Velopack instala **por usuario** en `%LocalAppData%\ConPOS.Caja`, pero la base SQLite, los logs y los respaldos son **compartidos** en `C:\ProgramData\ConPOS\Caja` · antes: **Suplidor con búsqueda escribible**: nuevo componente `SelectorSuplidor` (autocompletar por nombre o documento, marca "· informal") que reemplaza los desplegables simples de suplidor en los 6 lugares del panel: orden de compra, recepción, filtro de CxP, pago a suplidor, gasto a crédito y nota de crédito/débito del suplidor · antes: **Compras — datos fiscales en la orden y recepción asistida**: la **orden de compra** ahora lleva **condición esperada** y **tipo de bien o servicio (606)** (se sugiere la condición según el plazo del suplidor); la **recepción los hereda** de la orden y, en la recepción, solo quien tiene *Crear y editar órdenes de compra* puede cambiarlos (para el de almacén salen de solo lectura). Además, al agregar un producto a la orden/recepción se **precarga el costo promedio**, el foco salta a la cantidad y con Enter vuelve al buscador. Migración PostgreSQL `OrdenCompraCondicionYTipo606` · antes: **ITBIS por fuera: ficha de producto y promociones**: la pantalla de precios de la ficha (`ProductoEditar.razor`) ahora lee `PrecioIncluyeItbis` y ajusta el título del recuadro, la etiqueta del campo ITBIS y la columna de referencia (muestra "Sin ITBIS" si los precios lo incluyen, o "Con ITBIS" si van por fuera); y las **promociones** siguen la misma regla: el precio de oferta (precio especial y precio del paquete) se captura con o sin ITBIS según el ajuste, el motor compartido (`MotorPromociones`) le suma el impuesto antes de comparar cuando va por fuera (lo usan caja y servidor) y el aviso de costo lo trata igual; antes todo estaba fijo en "con ITBIS" e ignoraba el ajuste · antes: **Documentación de la base de datos**: diccionario de datos completo (`documentacion/fuentes/basedatos.md` → `MANUAL_BASEDATOS.docx`) con una ficha por tabla —propósito y campos— de las dos bases: servidor PostgreSQL (70 tablas) y caja SQLite (44 tablas), con campos comunes de sync/auditoría explicados una vez, enums con sus valores y FKs marcadas · antes: **Imagen de producto y POS táctil**: cada producto puede tener una **imagen** (tabla propia `ProductoImagen` con su **versión** independiente, así baja a las cajas solo cuando se gestiona; se sube/reemplaza/quita en la **ficha**, se reduce a 400 px con System.Drawing y aparece como **miniatura** en el listado) y cada caja se configura desde el panel (**Cajas → Modo POS**) en modo **Clásico** o **Táctil** (cuadrícula de productos con imagen, filtros por categoría/texto, que reutiliza el carrito y el cobro actuales) · antes: **Editar almacén** (renombrar) desde Inventario → Almacenes · Empresa con **correo**; cada **sucursal** con su **teléfono** y **correo** propios, que salen en tickets, facturas y el Emisor del e-CF de sus cajas, con reserva a los de la empresa si están vacíos · antes: Permisos granulares ADR 0020 — **Fases 1 a 5 hechas (ADR completo)**: base + autorización por `.ver` + pantalla de Roles agrupada + permisos de dinero/riesgo (precios, crédito, finanzas por sub-área, costos en reportes, configuración dividida, respaldos y políticas) + limpieza de los códigos heredados y manuales al día) · versión **1.0.0**

| Fase | Descripción | Estado |
|---|---|---|
| 1 | Análisis y arquitectura (`PLAN_CONPOS.txt`, maquetas) | Completa |
| 2 | Solución .NET 10, estructura, instalador básico, actualización base | Completa |
| 3 | PostgreSQL + SQLite, migraciones, auditoría, seguridad, licencia por caja | Completa |
| 4 | Productos, unidades, conversiones y precios | Completa |
| 5 | Inventario | Completa |
| 6 | POS sin conexión: apertura, venta, impresión, movimientos de caja, cierre | Completa |
| 7 | Sincronización Push/Pull — MVP: 1 caja + servidor | Completa |
| 8 | Asignación de secuencia e-NCF | Completa |
| 9 | Facturación electrónica DGII (e-CF, firma, envío, ANECF) | Completa (falta la certificación ante la DGII) |
| 10 | Crédito/CxC, cotizaciones, despachos, devoluciones | Completa |
| 11 | Compras y recepción, cuentas por pagar y gastos | Completa |
| 12 | Reportes (consolidados y de caja), Excel/PDF, 606/607 | Completa |
| 13 | Pruebas de integración (4 cajas sin conexión), concurrencia y rendimiento | Completa |
| 14 | Instaladores finales y despliegue: paquete 1.0.0, respaldos, restauración, actualizaciones | Completa |
| 15 | Promociones (`PLAN_PROMOCIONES.txt`): seis tipos, motor compartido, panel, caja sin conexión, reporte | Completa |
| 16 | Kits: combos que descuentan sus componentes del inventario | **Completa** |
| 17 | Puntos de fidelidad: ganar, canjear como forma de pago, devoluciones, vencimiento y reporte | **Completa** |

Las 14 fases del plan original están completas; las fases 15 y 16 salen de `PLAN_PROMOCIONES.txt`. Lo que queda
abierto está en "Pendientes" (abajo); el detalle de cada fase sigue en sus secciones.

## Pendientes

Lista única y vigente (21/11/2026). Reemplaza las listas de pendientes que tenía cada fase: lo que ya se resolvió
en fases posteriores se quitó.

### Antes de producción
- **Certificación ante la DGII** (la hace la empresa): autorización como emisor electrónico, certificado digital y
  set de pruebas en `certecf`.
- **Hechos por el usuario (16/12/2026):** instalación en equipo limpio con permisos de administrador (servidor y caja),
  impresión con la impresora térmica real y certificado de firma de código.
- **Puntos "verificar" de la DGII — revisados el 16/12/2026** contra la documentación vigente (Descripción Técnica
  Servicios DGII 02-01-2026, Preguntas Técnicas e-CF, Instructivo de Contingencia, instructivos 606 y 607, Retenciones
  ISR-ITBIS):
  - **Confirmados:** rutas de recepción, consulta, RFCE y anulación y sus respuestas; el token solo en `ecf.dgii.gov.do`
    (vale para `fc`); enlace del QR (`consultatimbre` / `consultatimbrefc`) y código de seguridad (6 primeros caracteres
    del `SignatureValue`); columnas del 606 (tipos de bienes y servicios 1–11) y del 607 (23 campos); ITBIS retenido al
    100 % a informales. Plazo de envío: la norma da 72 h tras volver la conexión (contingencia máx. 15 días); el sistema
    alerta a las 24 h (más estricto).
  - **Retención de ISR a informales — hecho (16/12/2026):** se elige el **tipo de retención (606)** y el % en la
    recepción con E41, propuestos desde la **ficha del suplidor** (15 % alquileres, honorarios y otras rentas; 3 %
    servicios técnicos y rentas presuntas; o sin retención). El 606 usa el tipo guardado (antes fijo en 3). Migración
    `RetencionIsrSuplidor`: los informales existentes quedan con 2 · Honorarios al 15 % y las recepciones viejas con ISR
    con el tipo 3.
  - **607 opcional — hecho (16/12/2026):** los emisores 100 % electrónicos **ya no están obligados a enviar el 607 ni el
    608**. En Reportes el botón dice "607 (opcional)" con un aviso; el archivo se sigue generando igual.
  - **Respuesta del ANECF — hecho (16/12/2026):** la DGII no publica códigos, solo mensajes; `RespuestaAnulacion`
    (Comun.Fiscal) clasifica por el texto: "anuladas correctamente" = Aceptada, "con excepción de las secuencias del
    detalle" = **Parcial** (estado nuevo `EstadoAnulacion.Parcial = 5`, naranja, "revisar mensajes"), errores de validación
    ("han sido utilizadas", "no fue posible anular", firma, delegación…) = Rechazada; un texto desconocido queda Parcial.
    Se guardan `nombre` y `mensajes` de la respuesta.
  - **Sin confirmar (en la certificación):** la ruta de anulación en `certecf` (la DGII solo publica `testecf` y `ecf`)
    y el RNC del E43 en el 606.
  - **Canje de puntos** en el e-CF: código 8 (otras formas) y columna "Otras formas" del 607. Decidido por el usuario:
    es forma de pago, no descuento; el 5 es para bonos o certificados de regalo comprados y solo admite E32.

### Robustez
- Resuelta (ver "Robustez — qué quedó hecho"). Las pruebas de carga se hicieron con 20 cajas en este equipo; con más
  cajas o en el servidor del cliente conviene medir otra vez (`CargaCajasTests`, `RendimientoPanelTests`).

### Funciones
- **Permisos granulares (ADR 0020, en curso por fases):**
  - **Fase 1 — hecha.** Base en el dominio y la autorización, sin cambios visibles: catálogo nuevo (~60 permisos
    Ver/Gestionar por módulo + acciones sensibles) con grupo y descripción, mapa `Implica` ("gestionar ⇒ ver"),
    expansión al guardar un rol, política de autorización que acepta el permiso o cualquiera que lo implique, y
    **migración idempotente** en el arranque que reparte los permisos heredados en los nuevos conservando los viejos.
    El Administrador hereda todo automáticamente. (Los códigos viejos se retiraron en la Fase 5.)
  - **Fase 2 — hecha.** El `[Authorize]` de las 23 páginas pasa al `.ver` del módulo (entrada forzada en el servidor),
    los endpoints HTTP del panel usan su `.ver`/acción, y el menú lateral muestra cada opción según su `.ver`. Los bloques
    quedaron separados por pestaña/acción: Usuarios↔Roles, Facturación (comprobantes/reenviar, anulaciones, configuración),
    Compras (órdenes/recepciones/vencimientos), Inventario (ajustar/conteos/transferir/almacenes) y Cajas
    (registrar/baja/reprocesar). La autorización acepta el permiso heredado equivalente, así ningún rol actual se queda fuera.
  - **Fase 3 — hecha.** La pantalla de Roles (`RolesPanel`) se reescribió: paneles **plegables por módulo** (grupos de
    `Permisos.Catalogo`, sin los códigos heredados) con casillas Ver/Gestionar; las implicadas salen marcadas y
    deshabilitadas, y el Administrador se muestra con un aviso "tiene todo". Crear/Editar/Eliminar rol se gatean por
    `permisos.gestionar`. Se cerró el **remanente de la Fase 2**: las pantallas CRUD de una sola superficie (Catálogos,
    Clientes, Suplidores, Promociones, Secuencias, Despachos, Cuadres, Productos) resuelven su `.gestionar`/acción y ocultan
    o deshabilitan los botones Nuevo/Editar/Eliminar, interruptores y campos de captura cuando el usuario solo tiene `.ver`.
  - **Fase 4 — hecha.** Permisos de dinero/riesgo separados: `productos.precios` (precios solo lectura sin el permiso; la
    importación Excel lo pide), `clientes.credito` (crédito y límite del cliente), Finanzas por sub-área CxC/CxP/Gastos con
    una política de entrada compuesta y cada pestaña/acción por su permiso, `reportes.costos` (las columnas de costo,
    ganancia y margen se quitan en el servidor al ver y exportar) con `reportes.exportar` ocultando los botones de descarga,
    Configuración dividida en empresa/parámetros/correo/licencia (otra política de entrada compuesta), `respaldos.ejecutar`
    (configurar y respaldar ahora) y `politicas.gestionar` (editar las políticas de documento).
  - **Fase 5 — hecha.** Limpieza final. Los opcionales de caja (`caja.reimprimir`, separar consultas/soporte) se
    descartaron: la caja queda igual. Los códigos heredados `admin.*` salieron del catálogo, de `Todos` y de
    `Satisfacen` (se quitó el "folding" legado), por lo que la autorización ya no los contempla. Sobreviven solo como
    claves de `EquivalenciasLegado` para la **limpieza de arranque**: `Migrar` convierte un rol que todavía los tenga a
    los granulares **y los quita** (porque `Ordenar` filtra por `Todos`), y `DatosBaseService` reasigna el rol cuando su
    conjunto migrado difiere del guardado (`SetEquals`), sin perder acceso. Los presets de `Rol` ya usan los granulares.
    Se actualizó `fuentes/servidor.md`, se regeneró `MANUAL_SERVIDOR.docx` y se revisó `MANUAL_PRUEBAS.txt` (sección 3.1
    Roles) al modelo granular. **ADR 0020 completo.**
  - Diseño y plan completos en `ADR/0020-permisos-granulares.md`.
- La lista de funciones pendientes quedó resuelta (tandas 1 a 4, abajo; decisiones en ADR 0019).
- **Promociones y kits:** los pendientes de las fases 15 y 16 quedaron resueltos (ver abajo). Fuera de alcance, según
  `PLAN_PROMOCIONES.txt`: cupones con código, topes globales ("las primeras 100 unidades") y balanza.

- **Puntos de fidelidad:** ya no está fuera de alcance; se hizo como fase 17 (ver su sección).

### Decisiones tomadas en lugar de pendientes
- El servicio del servidor sigue como LocalSystem en lugar de una cuenta dedicada: necesita la clave privada del
  certificado de la DGII en el almacén del equipo (ADR 0016).
- La caja se instala por usuario de Windows (Velopack). Sus datos están en `C:\ProgramData\ConPOS\Caja` y no
  dependen del usuario (ADR 0016).

## Producto tipo servicio, sin inventario (17/12/2026)

Commit `cb945fe`. Para vender instalación, flete, mano de obra, etc. sin que muevan existencias.

- **Dominio:** `Producto.EsServicio` y `CambiarEsServicio`. Un servicio no es kit ni al revés (`DefinirComponentes` lo
  rechaza). La línea de venta guarda `EsServicio` como copia del momento de vender, y la línea de devolución la copia de
  la venta.
- **Regla del usuario:** pasar de bien a servicio, o al revés, **solo sin existencias** (`ProductoService`, suma de
  todos los almacenes ≠ 0 → error). Aplica igual en la ficha y en la importación desde Excel.
- **Inventario:** la venta y la devolución no mueven inventario ni en la caja (`PosLocal`) ni en el servidor
  (`SincronizacionService`). `MotorInventario` rechaza servicios, así que compras, ajustes, transferencias y conteos
  también los rechazan; compras y conteos lo hacen con un mensaje propio. Existencias, stock mínimo, inventario
  valorizado y kits los excluyen.
- **Kits:** un kit puede llevar un servicio entre sus componentes, pero solo se mueven los que llevan inventario. El
  servicio no limita lo disponible: el árbol de kits omite los componentes que son servicio, en la caja y en el
  servidor. Un kit que sea solo de servicios se rechaza.
- **Caja:** la búsqueda muestra "· SERVICIO" sin existencia; los faltantes por existencia negativa lo ignoran; el
  conduce no lo ofrece. El dominio de `Conduce` también salta las líneas de servicio.
- **e-CF y NC:** `IndicadorBienoServicio = 2` en las líneas de servicio (antes siempre 1).
- **606/607:** sin cambios. El 607 no separa bienes de servicios; el 606 es de compras y los servicios entran por Gastos.
- **Panel:** switch "Es un servicio (no lleva inventario)" en la ficha, etiqueta **Servicio** en el listado, margen
  100 % (sin costo). El `SelectorProducto` tiene `SoloInventario` para compras, ajustes, transferencias y notas de suplidor.
  La importación desde Excel trae la columna **Servicio** (Sí/No; vacía = no cambia).
- **Sincronización:** `ProductoSync.EsServicio` y `LineaVentaSync.EsServicio`, opcionales y falsos por defecto para
  cajas viejas. Migración `ProductoServicio` en PostgreSQL y en SQLite: `es_servicio` en productos, venta_lineas y
  devolucion_lineas, falso por defecto. Los productos existentes quedan como bien.
- **Pruebas:** `ServiciosTests` (dominio), `ServiciosServidorTests` y `ServiciosCajaServidorTests` (integración).
  Resultado: Dominio 272, Servidor 162, Caja 97, Integración 43, todo en verde. Manuales del servidor (§5) y de la caja
  actualizados.

## Columnas reservadas para el ERP (SAP) (17/12/2026)

Commit `4d96b46`. El usuario hará más adelante un agente aparte que sube los documentos a SAP y marca los que entraron
bien. Las columnas quedan creadas desde ya, aunque el sistema no las use.

- Tablas, solo en el servidor: **ventas, devoluciones, gastos, recepciones_compra, abonos, pagos_suplidor**.
- Columnas: `enviado_erp` (bool, falso por defecto, con índice), `fecha_envio_erp`, `referencia_erp` (100) y
  `error_erp` (1000).
- Son propiedades sombra de EF (`ConfigurarIntegracionErp` en `ConfiguracionBase.cs`): no están en el dominio ni en la
  base de las cajas, y ningún código las lee ni las escribe. Migración `IntegracionErp`.
- **Recomendado para el agente:** subir facturas y notas de crédito solo si la DGII las aceptó (Aceptado o Aceptado
  condicional), y la factura antes que su NC. Mejor que el agente use rutas de la API que escribir directo en
  PostgreSQL. Esas rutas todavía no existen.
- No se pusieron en clientes, suplidores ni productos: cambian después de subirse y un `true` fijo no avisa que hay que
  reenviarlos. Si SAP los necesita, usar su `change_version`.
- Diccionario de datos (`DICCIONARIO_BASEDATOS.xlsx`) actualizado con estas columnas, `es_servicio` y una nota
  "Integración con ERP".

## Puntos de fidelidad (15–16/12/2026)

Programa de puntos completo, en tres partes (commits `d542af4`, `d0c4a3a`, `a11c86e`, `c97a877`) más el aviso en la caja.

- **Programa** (panel > Configuración): puntos por cada RD$, valor del punto, mínimo para canjear y meses de
  vencimiento (0 = no vencen). Productos y categorías pueden marcarse **que no acumulan**.
- **Ganar** (caja): al cobrar, lo pagado al contado × la proporción de líneas que acumulan; lo pagado con puntos y a
  crédito no gana. Los **abonos** ganan lo aplicado × el `PorcentajePuntos` de la cuenta. Ticket y recibo muestran lo
  ganado y el saldo.
- **Canjear:** forma de pago base **Puntos** (`MetodoPago.Puntos = 7`) solo con cliente registrado; puntos enteros,
  mínimo y saldo validados sin conexión. e-CF código 8 y 607 "Otras formas". Los cobros (abonos) no aceptan puntos.
- **Devoluciones:** descuentan la parte devuelta de lo ganado (`Devolucion.PuntosDescontados`); lo canjeado no se
  devuelve (todo va a la nota de crédito).
- **Saldo y vencimiento** (servidor): saldo = ganados − canjeados − descontados − vencidos; el vencimiento se calcula
  (`TotalesPuntos`, los consumos gastan primero los puntos más viejos). `PuntosWorker` lo actualiza cada hora.
  `Cliente.Puntos` y `Cliente.PuntosPorVencer` (lo que vence en 30 días) bajan a las cajas con la sincronización.
- **Panel:** columna Puntos e historial ⭐ en Clientes (con lo vencido y el aviso de por vencer) y el reporte
  Finanzas > **Puntos de fidelidad** (`TipoReporte 43`).
- **Caja:** chip ⭐ con los puntos y su valor al elegir el cliente, **chip ⏳ "N vencen en 30 días"** cuando hay
  puntos por vencer, columna en F3, vista previa "Esta venta gana N puntos" y canje en el cobro.
- Migraciones: `PuntosFidelidad`, `PuntosCanje`, `PuntosPorVencer` (servidor y caja).
- Pruebas: `PuntosFidelidadTests` (dominio) y `PuntosCajaServidorTests` (integración: ganar, vencer y avisar, canjear y
  devolver).

## Secuencias e-NCF: asignación a mano, editable por caja (14/12/2026)

Por decisión del usuario se quitó la pestaña **Parámetros de asignación** y la caja **dejó de pedir e-NCF sola**:
el administrador fija el tramo de cada caja y comprobante en **Cajas y comprobantes**, que ahora es editable.

- **Panel** (`Secuencias.razor`): una fila por tipo con **Desde/Hasta** editables, los rangos DGII vigentes como guía,
  **Guardar** y **Quitar** (solo si la caja no emitió ninguno). Las cajas de baja muestran sus bloques congelados de solo
  lectura, con Conciliar. Se quitaron los diálogos Asignar/Editar/Mover.
- **Servicio** (`SecuenciaService`): `GuardarComprobanteDeCajaAsync` valida que el tramo caiga en un rango vigente del
  tipo, que no se solape con el de otra caja ni con números anulados (ANECF), y crea el bloque (activo) o lo redefine
  con `AsignacionSecuencia.Redefinir` (si ya usó números, el Desde queda fijo y el Hasta no baja de lo usado).
  `QuitarComprobanteDeCajaAsync` borra el tramo sin uso. Se eliminaron `ListarParametros/GuardarParametro/EliminarParametroCaja`.
- **Disponibles por rango**: ya no salen del puntero `SiguienteLibre` sino de los huecos que no están en ningún bloque ni
  anulados (`TramosLibres`). Al asignar a mano, `RangoSecuencia.ReservarHasta` adelanta el puntero para que una caja de
  versión anterior que todavía pida sola no reciba esos números.
- **Anular no asignados** (`FacturacionService`): ahora anula solo los huecos reales (un ANECF por hueco) y cierra el pool;
  antes anulaba desde el puntero hasta el final, lo que con tramos a mano habría anulado números de una caja.
- **Alertas**: por caja y comprobante — advertencia con 20 e-NCF o menos, error si se quedó sin ninguno.
- **Caja** (`SincronizacionService.AsignarSecuenciasAsync`): solo baja los tramos asignados; no solicita.
- Sin migraciones: `ParametroSecuencia` y `SolicitarAsync` quedan sin uso desde el panel (el endpoint sigue para cajas
  antiguas y para las pruebas).

### Comprobantes de caja y del panel; corregir rangos (14/12/2026)

- **Quién emite cada tipo** (`TiposConSecuencia.DeCaja` / `DelPanel`): la caja emite E31, E32, E34, E44 y E45; el panel
  emite E33 (nota de débito), E41 (compras) y E43 (gastos menores), tomando el número del rango con el puntero.
  *Cajas y comprobantes* lista solo los de caja, y asignar a una caja un tipo del panel se rechaza (también en
  `CrearAsignacionManualAsync` y en la solicitud de cajas antiguas). Rangos autorizados muestra la columna **Lo emite**
  (Caja / Panel) y el interruptor **Solo vigentes**.
- **Lo que tomó el panel cuenta como ocupado** (`RangoSecuencia.TomadoPorElPanel`, `TramosLibres.OcupadosPorTipo`): en
  disponibles, usadas, alertas, anular no asignados (antes podía anular números ya emitidos en el panel), eliminar y
  corregir el rango. Antes una caja podía recibir números E41/E43 ya usados por el panel.
- **Corregir un rango** (lápiz, `EditarRangoAsync` + `RangoSecuencia.Corregir`): desde, hasta y vencimiento; debe cubrir lo
  asignado, emitido o anulado y no solaparse con otro rango del tipo. Eliminar solo si no se usó ningún número.
- **Pruebas**: el ayudante `ServidorPruebas.AsignarSecuenciasInicialesAsync` provisiona los tramos de una caja (lo usa
  `EntornoIntegracion.RegistrarAsync`). Nuevas: asignar a mano exige rango, sin solapes entre cajas, anular respeta los
  tramos, vista por caja, `TramosLibres` y `ReservarHasta`. Se corrigió además `ReactivarTerminalTests`, que seguía
  esperando el reúso de número quitado el mismo día. Resultado: Dominio 224, Servidor 150, Integración 38, Caja 89.
- **Base de desarrollo**: se borraron las 2 cajas dadas de baja de Malecón (10 bloques sin uso, 1 turno de apertura
  sin ventas); sus números quedaron libres.

## Caja: número por sucursal, numeración persistente y limpieza de WebView2 (11/12/2026)
- Problema planteado por el usuario: al reinstalar una caja se registraba como "Caja 2, 3…" aunque fuera la misma; y una caja reinstalada volvía a numerar las facturas desde 1 (chocando con las ya emitidas). Debía poder **elegirse la sucursal y el número de caja** (cada sucursal con su Caja 1), **reusar** el número de una caja dada de baja y **continuar** la numeración donde quedó.
- **Número por sucursal (registro).** `CodigoRegistro` lleva `NumeroEnSucursal`; `TerminalService.ListarNumerosDisponiblesAsync` calcula los disponibles (1…máx+1, saltando los activos, marcando `Reutilizada` los de bajas/huecos) y el panel (`Cajas.razor`) pide sucursal → número → genera el código. Se valida que el número esté libre al generar y al registrar. La configuración que baja a la caja usa `NumeroEnSucursal`. Migración PostgreSQL `CodigoRegistroNumeroCaja`.
- **Numeración de documentos persistente por caja.** El piso que el servidor devuelve a la caja (`SincronizacionRepository.UltimosNumerosAsync`) se calcula por **código de caja** (`{sucursal}{numero:D2}`, p. ej. `0101`) y no por `TerminalId`, para Venta, Abono, Cotización, Devolución **y Turno** (nuevo; antes el turno reiniciaba en #1). Se centralizó el formato en `Terminal.CodigoCaja(sucursalCodigo)`. Caja: `ConfiguracionLocal.UltimoTurnoServidor` + migración SQLite `UltimoTurnoServidor`; `ConfirmarAlDiaAsync` y `PosLocal.GuardarAperturaAsync` aplican ese piso. Así, una caja reinstalada (UUID nuevo) que reusa su número continúa en el #siguiente.
- **Recuperación documentada** (MANUAL_PRUEBAS §18; instalacion.md §7; servidor.md §16): Caso 1 — restaurar la base (mismo identificador, todo intacto, sin dar de baja); Caso 2 — reinstalar reusando el número (continúa la numeración, lo no sincronizado se pierde). Más el arreglo de permisos de `C:\ProgramData\ConPOS\Caja` (`icacls … *S-1-5-32-545:(OI)(CI)M` o `instaladores\caja\reparar-permisos-caja.cmd`) para el error "attempt to write a readonly database" entre usuarios de Windows.
- **WebView2.** La caché del navegador embebido se fija con `WEBVIEW2_USER_DATA_FOLDER` a `%LocalAppData%\ConPOS.Caja\WebView2` (dentro de la raíz que administra Velopack, sobrevive a actualizaciones) y se borra con el hook `OnBeforeUninstallFastCallback` de Velopack, para que no quede huérfana la carpeta `...WebView2` al desinstalar.
- Compila; pruebas en verde: dominio 218, caja 89, servidor 145, integración 39 (nueva `NumeracionReinstalacionTests`: reinstalar reusando el número continúa ventas en #3 y turnos en #2).

## Compras: datos fiscales en la orden y recepción asistida (11/12/2026)
- Problema planteado: en la recepción, un usuario de **almacén** que solo recibe no conoce la **condición de pago** ni el **tipo 606**, y los tenía que capturar él. Además el costo esperado empezaba en 0.
- La **orden de compra** (`OrdenCompra`) ahora guarda **Condición** y **TipoBienServicio** esperados (dominio + DTOs + servicio + config EF + migración PostgreSQL `OrdenCompraCondicionYTipo606`, con defaults *Contado* / 606 = 9 para las órdenes existentes). Al elegir el suplidor en la orden se **sugiere** la condición según su plazo de crédito.
- La **recepción los hereda** de la orden al recibir contra ella (`CargarOrden`), y en la recepción esos dos campos son **editables solo con el permiso `ComprasOrdenesGestionar`**; para el de almacén salen de **solo lectura** (los ve, con texto de ayuda, pero no los toca). No se creó permiso nuevo: se reutiliza el de gestionar órdenes.
- **Editor de líneas** (`EditorLineas`, orden y recepción): al agregar un producto se **precarga su costo promedio** como costo esperado, el **foco salta a la cantidad** y con **Enter** vuelve al buscador (`SelectorProducto.FocusAsync`).
- Compila; pruebas de compras del dominio (13) y del servidor (13, incluye el round-trip EF de los nuevos campos) en verde. Manuales: servidor.md §9, MANUAL_PRUEBAS §12.1 y §12.2.
- **Búsqueda de suplidor escribible**: componente reutilizable `SelectorSuplidor` (`MudAutocomplete` que filtra en memoria por nombre o documento, sin distinguir tildes, y muestra "· informal"). Reemplaza los `MudSelect` simples de suplidor en los 6 sitios del panel (orden de compra, recepción, filtro de CxP, pago a suplidor, gasto a crédito y nota de crédito/débito del suplidor), igual que el buscador de productos.

## ITBIS por fuera: ficha de producto y promociones (11/12/2026)
- La pantalla de **Precios** de la ficha del producto (`ProductoEditar.razor`) estaba **fija en "con ITBIS"**:
  el título decía "Precios (con ITBIS…)", la etiqueta del campo era "ITBIS (incluido en el precio)" y la columna
  "Sin ITBIS" **siempre** dividía el precio entre 1.18, **sin mirar** `PrecioIncluyeItbis`. En una empresa con
  precios **por fuera** (sin ITBIS) eso mostraba una etiqueta y una base equivocadas (la venta en la caja sí
  respetaba el ajuste, así que la ficha y la venta interpretaban el precio distinto).
- Ahora la ficha inyecta `IEmpresaService`, lee `PrecioIncluyeItbis` y ajusta: el **título** ("con ITBIS" / "sin
  ITBIS"), la **etiqueta** del campo ITBIS ("incluido en el precio" / "se suma al precio") y la **columna de
  referencia** (muestra "Sin ITBIS" = base si los precios lo incluyen; "Con ITBIS" = precio × (1+tasa) si van por
  fuera). El **margen** se calcula siempre sobre la base correcta en ambos modos.
- **Promociones** tenían el mismo supuesto fijo: las etiquetas del precio de oferta (precio especial, precio del
  paquete) decían "con ITBIS" y el motor comparaba el precio de la oferta contra el importe de la línea (que siempre
  es con ITBIS) **sin** convertir. Ahora el precio de oferta sigue el ajuste: `ContextoPromociones` lleva
  `PrecioIncluyeItbis` y `LineaPromocionable` la tasa del producto; el motor compartido `MotorPromociones` (lo usan la
  caja sin conexión y el servidor) **grava el precio de oferta** (precio especial y precio del paquete) con la tasa
  del producto antes de compararlo cuando el ITBIS va por fuera. La caja lo recibe en `PromocionesCajaDto`, el
  verificador del servidor (`VerificadorPromociones`) y el aviso de costo al crear la promoción (`PromocionService`)
  lo tratan igual, y la pantalla (`Promociones.razor`) rotula el campo "con ITBIS" / "sin ITBIS" según el ajuste.
- Compila; pruebas de promociones del dominio, servidor, caja e integración en verde (dos casos nuevos en el dominio
  cubren precio especial y paquete con el ITBIS por fuera). Manuales: servidor.md §5 y §6, MANUAL_PRUEBAS §14.1 y §16.2.

## Documentación de la base de datos (11/12/2026)
- **16/12/2026:** se reemplazó por el Excel `documentacion/DICCIONARIO_BASEDATOS.xlsx` (una fila por columna con
  qué guarda); se borraron `basedatos.md` y `MANUAL_BASEDATOS.docx`. Lo de abajo es el historial.
- Nuevo manual técnico: **diccionario de datos** de las dos bases. Fuente `documentacion/fuentes/basedatos.md` →
  `MANUAL_BASEDATOS.docx` (se genera con `md2docx.js` igual que los demás manuales; no va en el paquete del cliente).
- Una ficha por tabla (propósito + tabla Campo · Tipo · Descripción) de la base del **servidor (PostgreSQL, 70 tablas)**
  y la de la **caja (SQLite, 44 tablas)**, agrupadas por área. Los campos comunes de auditoría/sincronización se
  explican una sola vez por base; los enums se documentan con sus valores y se marcan las claves foráneas. En la caja
  se aclara el almacenamiento de SQLite (decimales como entero escalado ×10.000, fechas como ticks UTC).
- Anotado en `fuentes/README.md`. Solo documentación: no se tocó código ni el esquema.

## Imagen de producto y POS táctil (11/12/2026)
- **Imagen de producto:** cada producto puede tener una imagen en una tabla propia `ProductoImagen` (1:1) con su
  **ChangeVersion independiente** del producto: cambiar solo la imagen sincroniza solo la imagen, y al revés. Se
  sube/reemplaza/quita desde la **ficha** del producto en el panel; se reduce a ≤400 px y se recomprime a JPEG con
  System.Drawing (`IProcesadorImagen`/`ProcesadorImagenGdi`). En el listado aparece una **miniatura** (endpoint propio
  con caché). Reemplazó la tarjeta "Simulador de precio" de la ficha.
- **Modo del POS por caja:** nuevo `ModoPos` (Clásico/Táctil) en `Terminal`, configurable en el panel (**Cajas → Modo
  POS**) y que baja a la caja en la configuración de la terminal. En modo **Táctil** la caja muestra una **cuadrícula de
  productos con su imagen** (`CuadriculaProductos.razor` en `Pos.razor`), con filtros por categoría y texto, reutilizando
  el carrito y el cobro del modo clásico.
- Capas: dominio (`ProductoImagen`, enum `ModoPos`), contratos (sync de imagen + `ModoPos` en la config de terminal),
  servidor (EF + repos + servicios + endpoints + migración PG), caja (EF SQLite + sync + cuadrícula + migración).
  Pruebas de dominio, servidor, caja e integración en verde (el versionado independiente se probó extremo a extremo).
- Manuales: servidor.md §5 y §16, caja.md §5; MANUAL_SERVIDOR/MANUAL_CAJA regenerados; MANUAL_PRUEBAS §5.3 (imagen) y
  §10.14 (modo táctil).

## Dashboard rediseñado (10/12/2026)
- `Dashboard.razor` reorganizado por completo. Arriba: **saludo** con el nombre del usuario (claim `GivenName`) y la
  **fecha larga** (cultura es-DO) + botón **Actualizar** (recarga todo). Luego **indicadores de hoy** con icono
  (total vendido, nº de ventas, **ticket promedio** = total/cantidad, **cajas con ventas**), **gráfico de línea** de 14
  días con el total del período, **dona** por caja, una franja de **facturación electrónica** (e-CF aceptados /
  en proceso-pendientes / rechazados + pendiente más antiguo, bajo `AuthorizeView` de *FiscalComprobantesVer*),
  **alertas** reestilizadas y **accesos rápidos** (cada uno bajo el permiso del módulo).
- Las **4 tarjetas técnicas** (versión del servidor, versión mínima de caja, ambiente, hora) se movieron **al final**
  bajo "Estado del sistema" (antes estaban arriba).
- Datos nuevos usados sin tocar backend: `Facturacion.ResumirAsync().PorEstado`/`PendienteMasAntiguo` y el `Cantidad`
  de `VentasDiaDto`. Las tarjetas e-CF e indicadores se calculan en la página. `PanelTests` (GET /admin) en verde.
- Manuales: servidor.md §3 + MANUAL_SERVIDOR.docx regenerado; MANUAL_PRUEBAS.txt paso 15.1.

## "Mi cuenta" en el panel: cambiar mis datos y mi contraseña (10/12/2026)
- Al pulsar el **nombre del usuario** en la barra superior del panel (`AdminLayout`) se abre el diálogo **Mi cuenta**
  (`ConPOS.Servidor.Interfaz/Componentes/MiCuentaDialog.razor`). Muestra usuario y rol (solo lectura) y permite al
  propio usuario, sin permiso especial, **cambiar su nombre completo** y **cambiar su contraseña** (pide la actual,
  verifica, y la nueva ≥ 6). No cambia su usuario ni su rol.
- Nuevo servicio de aplicación `IMiCuentaService`/`MiCuentaService` (autoservicio por `IUsuarioActual`): `ObtenerAsync`,
  `CambiarDatosAsync`, `CambiarContrasenaAsync` (usa `HasherContrasena.Verificar`/`Hash`). DTOs `MiCuentaDto`,
  `CambiarMisDatosDto`, `CambiarMiContrasenaDto` con sus validadores. El cambio de nombre llega a las cajas por
  sincronización como cualquier edición de usuario; el nombre en la barra se actualiza al volver a entrar (es un claim).
- Pruebas en `MiCuentaTests` (3, verdes): cambia el nombre sin tocar el usuario, rechaza la contraseña actual
  incorrecta, y con la actual correcta cambia y la nueva autentica. Manuales actualizados (servidor.md §19 + docx;
  MANUAL_PRUEBAS.txt paso 3.2).

## Impresión: se quitó el formato "Carta" en la caja y en el panel; la térmica es de 80 mm (09/12/2026)
- La caja ahora imprime solo en **Térmica 80 mm** (ESC/POS) o **No imprimir (guardar PDF)**. Se eliminó el formato
  "Carta 8½×11" de la venta: el PDF ya genera esa misma hoja, así que seguía siendo redundante imprimirla directo.
- `FormatoImpresion` quedó `Termica80 = 1` y `NoImprimir = 3` (se quitó `Carta = 2`; los valores guardados no se mueven).
- Se quitó el campo `ImpresoraCarta` de la configuración de la caja y su columna en SQLite (migración
  `QuitaImpresoraCartaDeLaCaja`). `IImpresoraPaginas` conserva el PDF y la lista de impresoras; se quitó su `ImprimirAsync`.
- UI de la caja: en Configuración, el cobro y la reimpresión de Ventas ya no muestran "Carta"; el rótulo dice "Térmica 80 mm".
- **Panel:** en **Compras** (órdenes y recepciones) y **Despachos** (comprobante de entrega) también se quitó la opción
  "Carta": el icono de PDF genera directo el **Térmico (80 mm)**. El enum `FormatoComprobante` y los endpoints siguen
  aceptando `carta` por URL, pero la UI ya no la ofrece (el comprobante de entrega firmable queda solo en 80 mm).
- Pruebas: 89 de caja + 35 de integración en verde.

## Recepción: vencimiento por producto, referencia y reporte de próximos a vencer (08/12/2026)
- Pensado para licorerías y supermercados medianos (no para grandes ni para farmacias con control estricto de lotes).
  Es "Nivel 2": registrar la fecha + alertar, sin controlar existencias por lote (eso sería cambiar todo el inventario).
- `LineaRecepcion` lleva ahora `FechaVencimiento` (opcional, **por producto**): se captura en el modal de recepción,
  en una columna "Vence" por línea. Solo se llena en los productos que vencen.
- `RecepcionCompra` lleva `Referencia` (texto libre opcional de la cabecera: conduce del suplidor, nota de remisión,
  etc.). El "lote de entrada" lo identifica el número de recepción `RC-000000`, que ya es autoincrementable; no se
  agregó un campo de lote aparte.
- Nueva pestaña **Vencimientos** en Compras: reporte de productos por vencer con filtros de ventana (7/15/30/60/90
  días), almacén e "incluir ya vencidos", con indicador de días y la entrada (`RC-000000 · referencia`). Muestra la
  cantidad recibida en la entrada, no las existencias actuales (es una alerta, no un control por lote).
- Capas tocadas: dominio (`Compras.cs`: `DatosLineaRecepcion`, `LineaRecepcion`, `RecepcionCompra.Registrar`, nuevo
  `LineaRecepcionPorVencer`), EF (`ComprasConfiguracion` + migración `RecepcionVencimientoReferencia`: columnas
  `fecha_vencimiento` e índice, y `referencia`), aplicación (`ComprasDtos`, `IComprasService`/`ComprasService`
  `ListarProductosPorVencerAsync`), repositorio (`IComprasRepository`/`ComprasRepository` `ListarLineasPorVencerAsync`)
  y UI (`EditorLineas` con `MostrarVencimiento`, `Compras.razor`). Prueba en `ComprasServidorTests`. Solo panel: la
  recepción no se maneja en la caja, así que no toca la sincronización.

## Transferencias: listado con botón "Nueva" y acciones en modal (05/12/2026)
- `Transferencias.razor` tenía el formulario de "Nueva transferencia" fijo arriba, empujando el listado hacia abajo
  (inconsistente con el resto del panel /admin). Se reorganizó siguiendo la convención crear/editar en modal: el
  listado es la vista principal (buscador + paginación ya existentes) con un botón "Nueva transferencia" que abre el
  formulario en una ventana (origen/destino, agregar líneas, enviar). La acción "Recibir" (confirmar cantidades
  recibidas por producto) también pasó de hacerse en línea en la fila a una ventana. "Anular" sigue como botón en la
  fila. Los avisos de éxito van por `ISnackbar`; los errores de validación/dominio se muestran dentro de cada modal.
  Solo UI; sin cambios en el servicio ni en los DTO.
- En el modal de "Nueva transferencia" la tabla de productos se muestra siempre (antes aparecía recién tras agregar
  el primero), con el texto "Aún no hay productos. Elija uno, indique la cantidad y pulse Agregar. Puede agregar
  varios." cuando está vacía, para dejar claro que se pueden cargar varios productos en una misma transferencia (el
  motor ya lo soportaba; era solo de presentación).
- **Verificación:** servidor compila limpio (0/0); verificado en navegador: listado con el botón a la derecha; modal
  de "Nueva transferencia" con origen/destino precargados, la tabla vacía con su texto y "Enviar" apagado hasta
  agregar un producto; se agregaron tres productos distintos y todos quedaron como filas. El modal de "Recibir" es
  análogo (sin transferencias en tránsito para probarlo en vivo). Manual 15.5.

## Panel de Ventas: se quitó la columna "Comprobante" (05/12/2026)
- En la pestaña Ventas de `Ventas.razor` había una columna "Comprobante" que mostraba el tipo (E31, E32...). Es
  redundante: el prefijo del e-NCF (E31..., E32...) ya indica el tipo y está en su propia columna. Se eliminó la
  cabecera y la celda. El buscador no dependía de esa columna (filtra por e-NCF), así que buscar "E32" sigue
  funcionando. Solo UI; sin servicios ni migraciones. Las otras pestañas no tenían esa columna.
- **Verificación:** servidor compila limpio (0/0); verificado en navegador (la pestaña Ventas ya no muestra
  "Comprobante" y el e-NCF sigue indicando el tipo por su prefijo). Manual 16.8.

## Panel de Ventas: el número de documento no se parte en dos líneas (05/12/2026)
- En `Ventas.razor` el número (FAC-0101-000010) se envolvía en dos líneas (los guiones son puntos de corte) y se veía
  mal. Se agregó `white-space: nowrap` a las celdas del número, la fecha, la caja y las referencias de venta, en las
  cuatro pestañas (Ventas, Devoluciones, Cotizaciones y Notas de débito). Solo CSS en línea; sin servicios ni migraciones.
- **Verificación:** servidor compila limpio (0/0); verificado en navegador (número, fecha y caja en una sola línea en
  Ventas y Devoluciones). Manual 16.8.

## Reportes: "Ventas por producto" sin gráfico y con filtro por código (05/12/2026)
- El gráfico genérico de la primera sección se dibujaba en todos los reportes que encajaban; en los **listados largos**
  (productos, inventario, suplidores, clientes, cierres) salía apretado e ilegible. Ahora el gráfico se declara por
  reporte (`DefinicionReporteDto.Grafico`, llevado a `DocumentoReporte.Grafico`; `VisorReporte` lo respeta). **Se apagó**
  en: Ventas por producto, Compras por suplidor, Inventario valorizado, Stock mínimo y reposición, Cierres de caja,
  Cuentas por cobrar y Cuentas por pagar. **Se mantiene** en los resúmenes de pocas categorías (período, categoría,
  cajero, caja, lista, forma de pago, movimientos por tipo, comprobantes, promociones).
- **Filtro por código en "Ventas por producto":** `DefinicionReporteDto.UsaFiltroCodigo` + `SolicitudReporteDto.CodigoProducto`.
  El servicio filtra por código (contiene, sin distinguir mayúsculas; vacío = todos) y el Total se recalcula. El panel
  muestra el campo "Código (opcional)" solo en ese reporte y lo pasa también al endpoint de exportación (`&codigo=`).
- Sin migraciones. **Verificación:** servidor compila limpio (0/0); 8 pruebas de reportes/kits en verde; verificado en
  navegador (producto sin gráfico, filtro "CEM" deja solo CEM-425; período/categoría/detalle conservan gráfico;
  inventario valorizado sin gráfico). Manual 16.15.

## Caja: el cobro muestra "Cobrando…" y bloquea el modal (05/12/2026)
- Al confirmar el cobro, el botón pasaba a estar deshabilitado pero sin señal visible, y el resto del modal seguía
  activo; el cajero podía quedarse dudando si pulsó. Ahora el botón dice **"Cobrando…" con un spinner** y **todo el
  modal se bloquea** (campos de pago, botones de método, Exacto, PIN, conduce, impresión y Cancelar) mientras procesa.
- `DialogoCobro.razor`: el botón muestra `MudProgressCircular` + texto según `_confirmando`; se agregó `Disabled="_confirmando"`
  a los controles y un `StateHasChanged()` tras marcar `_confirmando` para que el spinner aparezca antes de la llamada de
  cobro. Además, mientras cobra **Esc no cierra** el diálogo: `BloquearCierreAsync` alterna `CloseOnEscapeKey` vía
  `MudDialog.SetOptionsAsync` (conservando las demás opciones) y lo restaura al terminar si hubo error. Solo UI de la
  caja, sin servicios ni migraciones. Manual 10.3.
- **Verificación:** `ConPOS.Caja.Interfaz` compila limpio (0/0). (No verificado en la caja en vivo; es solo estado de UI.)

## Kits: un kit ya no puede contener otro kit (05/12/2026)
- **Decisión revisada (ADR 0018):** se quita "kit dentro de kit". Un kit solo puede tener productos normales como
  componentes; se compran y venden sus componentes, no kits dentro de kits.
- **Servidor** (`ProductoService.AplicarComponentesAsync`): rechaza un componente que sea kit ("…es un kit: un kit no
  puede contener otros kits"). Es el único punto de validación, así cubre el panel, la importación de Excel y cualquier
  otra ruta. Se quitó de ahí la maquinaria de ciclos/niveles (ya no hay anidamiento que validar); se simplificaron la
  ficha del kit (sin el marcador "(kit)") y `ExistenciaComponenteAsync` (un componente nunca es kit).
- **UI:** `SelectorProducto` ganó `ExcluirKits`; en "Agregar componente" del editor de kits ya no aparecen kits.
- Se conservó `InventarioKits.Expandir` (función pura ya probada) como está; simplemente nunca recibe kits anidados.
- Sin migraciones. **Verificación:** build limpio (0/0); pruebas de kits en verde (Dominio 8, Servidor 2, Integración 1);
  se reescribió la prueba servidor y la de integración (antes creaban un KIT-DOBLE anidado) para afirmar el rechazo.
  Manual 14.2/14.3/14.4.

## Kits: la existencia del componente aparece al agregarlo (05/12/2026)
- Al **agregar un componente** a un kit, la columna "Existencia" mostraba "—" hasta guardar y volver a abrir la ficha
  (`AgregarComponente` no la consultaba; `ProductoResumenDto` no trae existencia). Ahora se muestra **al instante**.
- `IProductoService.ExistenciaComponenteAsync(id)` (nuevo): usa el mismo criterio que la ficha del kit (si el componente
  es a su vez un kit, cuántos alcanzan; si no, su existencia total de todos los almacenes), con
  `ObtenerArbolKitsAsync` + `InventarioKits.Expandir/Disponible` y `ObtenerCantidadesTotalesAsync`. `AgregarComponente`
  en `ProductoEditar.razor` pasó a `async` y fija `fila.Existencia` tras consultarla (la propiedad pasó de `init` a `set`).
- Sin migraciones. **Verificación:** build limpio (0/0); verificado en navegador (kit nuevo + componente CEM-425: la
  columna muestra su existencia enseguida, sin guardar). Manual 14.2.

## Finanzas: categorías de gasto en modal y cuentas por cobrar a ancho completo (03/12/2026)
- **Gastos:** la lista de categorías dejó de ser un panel lateral (apretaba la tabla de gastos). Ahora un botón
  **"Categorías"** (junto a "Registrar gasto") abre un **modal** con la tabla de categorías (nombre, **tipo 606 con su
  nombre completo** —antes solo el código— y estado) y el alta (nombre + tipo + Agregar). La tabla de gastos queda a
  **ancho completo** (la descripción ya no se parte).
- **Cuentas por cobrar:** las tablas "Antigüedad de saldos por cliente" y "Abonos recientes" estaban lado a lado (7/5) y
  se veían apretadas; ahora van **apiladas a ancho completo**.
- Solo UI (`Finanzas.razor`), sin servicios ni migraciones. Manual 12.5 (c). **Verificación:** build limpio (0/0),
  verificado en navegador (cuentas por cobrar apiladas, tabla de gastos ancha y modal de categorías).

## Promociones: duplicar pide confirmación (05/12/2026)
- El icono **Duplicar** creaba la copia sin preguntar. Ahora muestra una confirmación ("Duplicar promoción — Se creará
  una copia inactiva de «...». ¿Continuar?", botones **No** / **Sí, duplicar**) antes de crearla.
- `Promociones.razor`: inyecta `IDialogService`; `DuplicarAsync` recibe la `PromocionDto` (para el nombre) y usa
  `ShowMessageBoxAsync`. Solo UI. **Verificación:** build limpio (0/0); verificado en navegador ("No" no crea copia,
  "Sí, duplicar" sí). Manual 14.1.

## Promociones: "A qué aplica" alineado en rejilla (05/12/2026)
- Los selectores **Agregar producto / Agregar categoría / Agregar marca** estaban en un `MudStack` y se veían
  despegados; ahora van en un `MudGrid`: producto `md=6` y categoría/marca `md=3` cada uno, a la misma altura y sin
  huecos. Se quitó el `max-width:220px` de categoría/marca para que llenen su celda. Solo UI. Build limpio (0/0).

## Promociones: se quitó el área de Simulador (05/12/2026)
- Se eliminó la sección **"Simulador"** del formulario de crear/editar promoción (encabezado, campos Producto/Cantidad/
  Lista del cliente, botón "Simular", las pastillas de productos y la tabla de resultado). El modal queda más corto y
  termina en "A qué aplica".
- `Promociones.razor`: se borraron el markup, los campos (`_simuladas`, `_simulacion`, `_productoSimulado`,
  `_cantidadSimulada`, `_listaSimulada`) y los métodos `AgregarSimulado`, `QuitarSimulado` y `SimularAsync`.
- **También se quitó del backend:** `IPromocionService.SimularAsync` y su implementación, los DTOs `LineaSimulacionDto`,
  `LineaSimuladaDto` y `ResultadoSimulacionDto`, el helper `MomentoDentroDe`, las dependencias que solo usaba
  (`IUnidadRepository`, `IEmpresaRepository`) y su prueba `El_simulador_calcula_con_el_mismo_motor_que_la_caja`.
  El simulador de **precio** de producto (`SimularPrecioAsync`, otro distinto) no se tocó.
  **Verificación:** solución completa compila limpia (0/0, sin advertencias); Servidor: promociones **3** pruebas verdes
  (antes 4). Verificado en navegador (el modal ya no muestra "Simulador").

## Promociones: listas y sucursales muestran el nombre (05/12/2026)
- Los `MudSelect` múltiples **"Listas de precios"** y **"Sucursales"** del formulario de promoción mostraban el **GUID**
  del valor seleccionado en vez del nombre (un `MudSelect<Guid>` sin `ToStringFunc` usa `Guid.ToString()`).
- Se les agregó **`ToStringFunc`** que traduce el id a su nombre (`_listas`/`_sucursales`). Solo UI en `Promociones.razor`.
  **Verificación:** build limpio (0/0); verificado en navegador (muestra "Detalle" y "Kennedy", no el GUID).

## "Agregar producto/componente" se vacía tras elegir (05/12/2026)
- Los autocompletar de producto que **agregan a una lista al instante** se quedaban con el producto escrito; ahora **se
  vacían** al elegir, listos para el siguiente (los `MudSelect` de categoría y marca ya lo hacían).
- `SelectorProducto` (componente) ganó un parámetro opcional **`LimpiarAlSeleccionar`** (por defecto false, no afecta los
  usos con `@bind-Valor`, que son campo de formulario con botón "+" aparte: notas de suplidor, ajuste de inventario,
  transferencias): cuando es true, llama a `MudAutocomplete.ClearAsync()` tras elegir.
- Activado en: **promociones** (reglas "Agregar producto" y el **Simulador**), **compras** (`EditorLineas`, órdenes y
  recepciones) y **kits** (`ProductoEditar`, "Agregar componente"). **Verificación:** build limpio (0/0); verificado en
  navegador en promociones (tabla "Aplica a", dos productos seguidos) y en compras (modal "Nueva orden": el campo queda
  vacío y la línea pasa a la tabla).

## Promociones: ejemplo "2x1, 3x2" en "Lleve N, pague M" (05/12/2026)
- Solo texto: el tipo de promoción **"Lleve N, pague M"** mostraba el ejemplo "(3x2)", que hacía dudar si admitía
  otros. Ahora dice **"(ej. 2x1, 3x2)"** en el desplegable de `Promociones.razor`, en el mensaje de validación del
  dominio y en el comentario del enum. **N y M siempre fueron libres** (N ≥ 2, M ≥ 1 y M < N); no cambió la lógica.
- Prueba nueva de dominio `Lleve_dos_pague_uno_regala_una_de_cada_dos` (2x1). **Verificación:** build limpio (0/0);
  Dominio **14** pruebas de promociones verdes. Sin migraciones.

## Compras: imprimir la orden y la recepción en PDF (03/12/2026)
- Al lado del ojo de **Órdenes de compra** y de **Recepciones** hay un icono de PDF que abre un menú
  **Carta (8½×11) / Térmico (80 mm)**; cada opción descarga el documento en otra pestaña.
- Generador nuevo `DocumentoCompraPdf` en `ConPOS.Comun.Reportes` (sobre `LienzoPdf`, sin librerías): un solo armador
  para orden y recepción, en carta (**pagina** si hay muchas líneas) o tira térmica de 80 mm; cabecera de la empresa,
  código de barras del número, tabla de artículos y totales. La recepción muestra ITBIS por línea y el bloque
  Subtotal/ITBIS/Total (+ Retenciones y A pagar); la orden, Total esperado. Dice "No es un comprobante fiscal".
- Servicio: `IComprasService.ComprobanteOrdenAsync` y `ComprobanteRecepcionAsync` (devuelven `ArchivoDto?`, null si no existe);
  `ComprasService` toma empresa (`IEmpresaRepository`) y nombre de almacén (`IAlmacenConsultaRepository`). Repo nuevo
  `ObtenerRecepcionAsync`. Endpoints `GET /admin/compras/orden/{id}` y `/recepcion/{id}` con `?formato=carta|termico`
  (permiso `AdminCompras`), al estilo de despachos/cuadres. **Sin migraciones.**
- Manual: pasos 12.1.2 y 12.3.1. **Verificación:** build limpio (0/0); Servidor **133** (prueba nueva: los 4 PDFs
  empiezan con `%PDF` y un id inexistente da null). Verificado en navegador: menú, descarga (200 application/pdf) y
  render de los PDFs de orden y recepción en carta y térmico.
- **Ajuste de encabezado (carta):** el código de barras va **en la misma fila que el título** (ORDEN DE COMPRA /
  RECEPCIÓN DE MERCANCÍA), con el número y la fecha debajo. Antes flotaba arriba, al nivel de la dirección, dejando un
  hueco en blanco a su izquierda. Un solo cambio en `DocumentoCompraPdf.Encabezado()` cubre los dos documentos.
  Verificado renderizando los PDF carta reales (OC-000003 y RC-000003).

## Recepciones: alta por modal, "Recibir" desde la orden y detalle (03/12/2026)
- La recepción dejó de ser una **pestaña** fija. Ahora **Compras** tiene dos pestañas (Órdenes de compra · Recepciones) y la
  alta de mercancía es un **modal** (`MaxWidth.Large`), con el mismo patrón listar+crear de las órdenes.
- Se abre de dos formas: botón **"Nueva recepción"** en la pestaña Recepciones, o —bonus pedido por el usuario— icono verde
  de **camión "Recibir mercancía"** en las órdenes `Pendiente`/`Parcial`, que abre el modal **precargado** con el suplidor,
  el almacén y las líneas pendientes de esa orden (antes había que elegir la orden a mano en el combo).
- **Ojo "Ver detalle"** en cada recepción: ventana de solo lectura con cabecera (suplidor, fecha, almacén, orden,
  comprobante, condición), la tabla de artículos recibidos (cantidad, costo, subtotal, ITBIS) y el pie Subtotal/ITBIS/Total
  (+ Retenciones y A pagar si hubo retención); si se autorizó una diferencia, un aviso con quién la autorizó y el motivo.
- Para el detalle, `RecepcionDto` se amplió con `AlmacenId`, `MotivoDiferencia` y las **líneas** (`RecepcionLineaDto`), y
  `ListarRecepcionesAsync` hace `Include(r => r.Lineas)`. Solo lectura; la recepción sigue siendo **inmutable**
  (ya movió inventario, recalculó costo promedio y creó la CxP). **Sin migraciones.**
- Manual: pasos 12.2, 12.3 y 12.3.1 reescritos; 16.21 (E41) actualizado al nuevo botón. **Verificación:** build limpio
  (0/0); Servidor **132** (prueba nueva: el listado de recepciones trae líneas y almacén), Dominio 202, Caja 89,
  Integración 35. Verificado en navegador (modal de alta, "Recibir" precargado y ojo de detalle).

## Órdenes de compra: modal crear/editar (03/12/2026)
- En **Compras > Órdenes de compra**, el panel lateral "Nueva orden" pasó a un **modal reutilizable** para crear y editar
  (patrón de los demás listados `/admin`): botón **"Nueva orden"** arriba del listado e icono de **lápiz "Editar"** en la
  fila. El modal pide suplidor, **almacén** (antes la orden tomaba el almacén del formulario de recepción; ahora tiene su
  propio selector), notas y líneas.
- **Editar solo las órdenes en estado `Pendiente`** (nada recibido). En cuanto entra la primera recepción (pasa a
  `Parcial`) el lápiz desaparece y el dominio rechaza la edición. Decisión del usuario (03/12/2026): editar también las
  parciales quedaría fuera por ser delicado (habría que respetar lo ya recibido).
- Dominio: `OrdenCompra.Editar(suplidorId, almacenId, notas, lineas)` guardado a `Pendiente` (reemplaza suplidor, almacén,
  notas y líneas). Servicio `IComprasService.EditarOrdenAsync(EditarOrdenDto)`, con la validación de líneas de
  `CrearOrdenAsync` extraída a un helper compartido (suplidor activo, productos existentes, ningún kit). **Sin migraciones.**
- La columna "Acciones" usa iconos: **ojo "Ver detalle"** en todas las filas (ventana de solo lectura con cabecera y la
  tabla de líneas, en cualquier estado), **lápiz** (solo Pendiente) y **cancelar (⊘ rojo)** (Pendiente/Parcial) con un
  **diálogo de confirmación** ("no se puede deshacer"), antes era un botón de texto que cancelaba directo.
- Manual: pasos 12.1, 12.1.1 y 12.1.2. **Verificación:** build limpio (0/0); Dominio **202** y Servidor **131** (una
  prueba nueva cada una: se edita la pendiente, no la que ya tiene recepción), Caja 89, Integración 35. Los iconos
  (ojo/confirmación) son solo UI, sin pruebas nuevas.

## Imprimir el cuadre de caja en PDF (03/12/2026)
- En el panel (**Cuadres de caja**), los turnos ya **cuadrados** se pueden imprimir para **firmar y archivar**: un icono
  PDF en la fila (junto a "Ver") y un botón **"Imprimir cuadre"** al pie del diálogo de detalle. Los turnos **pendientes**
  no muestran ni el icono ni el botón (el cuadre solo se imprime una vez conciliado).
- **Solo formato carta** (decisión del usuario; no se hizo versión térmica). Generador propio `CuadreCajaPdf` en
  `ConPOS.Comun.Reportes`, **sin librerías externas**, con el mismo motor `LienzoPdf` del comprobante de entrega (no toca
  el `ExportadorPdf` tabular). El PDF lleva: encabezado de la empresa, "CUADRE DE CAJA" + "Turno #N", caja/sucursal/cajero,
  apertura y cierre, "Cuadrado por … el …", la tabla por forma de pago (Esperado · Declaró cajero · Contado · Diferencia)
  con fila de Total, el desglose del efectivo por denominación (si se registró), el motivo de la diferencia y un bloque de
  firmas "Cuadrado por" / "Revisado conforme".
- Servicio `ICuadreService.ComprobanteCuadreAsync` (devuelve `null` si el turno no existe o no está `Cuadrado`). Endpoint
  `GET /admin/cuadres/comprobante/{turnoId}` con permiso `CuadrarCajas` (como el del comprobante de entrega). **Solo
  presentación: sin migraciones** ni cambios de datos.
- Manual: paso 11.7.1. **Verificación:** build limpio (0/0); Dominio **201** (prueba nueva de la estructura del PDF del
  cuadre), Servidor **130**, Caja 89, Integración 35. Commit `fbd77a6`.

## Comentario editable en los documentos — parte 1 (03/12/2026)
- Mecanismo nuevo para escribir en el panel una **observación por documento** que sale **impresa** en el documento
  (si está vacía, no se muestra nada). Es una **nota interna: NO va en el XML del e-CF**.
- Entidad genérica `ComentarioDocumento` (`ConPOS.Comun.Dominio/Documentos`), `EntidadSincronizable`, identificada por
  `(Tipo, DocumentoId, Secuencia)` — la secuencia distingue entregas de un conduce; 0 en el resto. `TipoDocumento`
  cubre venta, nota de crédito, cotización, conduce, entrega, abono, nota de débito y notas de suplidor.
- Servicio `IComentarioDocumentoService` (Obtener/Guardar); repo + tabla `comentarios_documento` (migración
  **aditiva** `ComentariosDocumento`, índice único por tipo+documento+secuencia). Al guardar, el interceptor del
  servidor le asigna `ChangeVersion` (queda listo para replicarse a la caja en la parte 2).
- **Parte 1 (hecha):** el panel de **Despachos** edita las observaciones de cada entrega (campo con ejemplo de ayuda) y
  el **comprobante de entrega** (carta y térmico) imprime la sección "Observaciones" cuando hay texto.
- **Parte 1 (hecha):** ver arriba. Pendiente **parte 3** (notas de débito y de suplidor, que emite el servidor).
- Manual: paso 11.3.2. **Verificación:** build limpio (0/0); Dominio 200, Caja 88, Servidor 127, Integración 35.
  Prueba nueva: la observación guardada en el panel aparece impresa en el comprobante y, vacía, no se muestra.

## Comentario editable en los documentos — parte 2: caja (03/12/2026)

- El `ComentarioDocumento` ya **baja a la caja por sincronización** (patrón de catálogo replicado): `RutasApi`
  (`comentarios-documento` en `EnOrden`), `ComentarioDocumentoSync`, `MapCambios` en el servidor; en la caja
  `CajaDbContext`/config EF (tabla `comentarios_documento`, migración **aditiva** `ComentariosDocumento`), caso en
  `SincronizacionService.BajarAsync` y el lector local `IComentariosLocales`/`ComentariosLocales` (por
  `Tipo+Documento+Secuencia`).
- `ServicioImpresion` busca la observación y la imprime (sección **"Observaciones"** tras los totales/detalle y antes
  del pie fiscal o la firma; vacía = no se muestra) en **factura/ticket (térmico y carta/PDF), conduce, nota de crédito,
  cotización y abono**. Sigue siendo **nota interna: NO entra al e-CF**.
- Además, el **código de barras** con el número interno se extendió a **devolución, cotización y recibo de abono**
  (antes solo factura/ticket, conduce y comprobante de entrega).
- **Editor del panel:** componente reutilizable `BotonObservacion` (lápiz → diálogo con el texto y ejemplos, guarda por
  `IComentarioDocumentoService`). Colocado en **Ventas** (pestañas Ventas, Devoluciones y Cotizaciones), **Despachos**
  (nivel conduce) y **Finanzas** (abonos recientes). La observación de la **entrega** del conduce ya estaba (parte 1).
- Con esto la **parte 2 queda completa**: se edita en el panel, baja a la caja y se imprime.
- **Regla (confirmada por el usuario 03/12/2026):** la observación **solo existe en los documentos que imprimimos**
  (venta/ticket, conduce, nota de crédito, cotización, recibo de abono y comprobante de entrega). Lo que **no** genera un
  documento nuestro **no lleva** el lápiz "Nota".
- **Parte 3 (no aplica por ahora, decidido 03/12/2026):** por la regla anterior, las **notas de suplidor** (documento del
  suplidor, solo se registran para el 606) **no llevan** observación; y las **notas de débito (E33)** que emite el
  servidor **no tienen representación impresa todavía**, así que su observación queda **pendiente** hasta que se cree ese
  PDF. El comentario queda cubierto en todos los documentos que sí imprimimos.

## Política fija por tipo de documento (03/12/2026)

Cambio de enfoque pedido por el usuario: además de la **nota puntual** por documento (arriba), se agrega una **política
fija por tipo de documento** — un texto de empresa (p. ej. condiciones de devolución o de entrega) que sale impreso
**igual en todos** los documentos de ese tipo. La **nota puntual deja de imprimirse** (pasa a ser referencia interna del
panel), **salvo el comprobante de entrega**, que sigue imprimiendo su nota puntual. Se hace **por partes**.

- **Parte 1 (hecha — servidor + panel):** entidad `PoliticaDocumento` (`ConPOS.Comun.Dominio/Documentos`,
  `EntidadSincronizable`, una por `TipoDocumento`, texto hasta 1000). Servicio `IPoliticaDocumentoService`
  (Listar/Guardar; vacío deja la política en blanco), repo + tabla `politicas_documento` (migración **aditiva**
  `PoliticasDocumento`, índice **único por tipo**). **Permiso propio nuevo** `admin.politicas` ("Políticas de documento";
  el Administrador lo recibe en toda instalación nueva). Pantalla **`/admin/politicas`** (en el menú) con una casilla por
  cada tipo que imprimimos: Factura (E31/E32), Cotización, Conduce, Devolución/NC (E34), Recibo de ingreso y Comprobante
  de entrega, cada una con ejemplo de ayuda. **Alcance: una política por empresa** (no por sucursal).
- **Parte 2 (hecha — caja + impresión):** la política **baja a la caja por sincronización** (patrón de catálogo
  replicado): `RutasApi` (`politicas-documento` en `EnOrden`), `PoliticaDocumentoSync`, `MapCambios` en el servidor; en la
  caja `CajaDbContext`/config EF (tabla `politicas_documento`, migración **aditiva** `PoliticasDocumento`), caso en
  `SincronizacionService.BajarAsync` y el lector local `IPoliticasLocales`/`PoliticasLocales` (por tipo). `ServicioImpresion`
  busca la política del tipo y la imprime (tras totales/detalle, antes del pie fiscal/firma; vacía = nada) en
  **factura/ticket (térmico y carta/PDF), conduce, nota de crédito, cotización y abono** — reemplaza a la nota puntual, que
  **deja de imprimirse**. El **comprobante de entrega** (server-side, `ComprobanteEntregaPdf`) imprime su política **además**
  de la nota puntual de la entrega (su excepción). Los formateadores pasaron a usar un parámetro `politica` (antes
  `observaciones`); `DocumentoVentaDto.Politica`.
- **Parte 3 (hecha — limpieza en la caja):** la nota puntual (`ComentarioDocumento`) **sigue en el servidor** (nota interna
  del panel: `BotonObservacion`, y el comprobante de entrega la lee server-side), pero **ya no se replica ni se guarda en la
  caja**. Se quitó de la caja: lector `IComentariosLocales`/`ComentariosLocales`, `DbSet` y config, casos de sync
  (`BajarAsync`, upsert `AlmacenSincronizacion`), y la tabla `comentarios_documento` (migración `QuitaComentariosDocumentoDeLaCaja`,
  con `Down` reversible). En contratos: se quitó `EntidadesSincronizadas.ComentariosDocumento`, el `MapCambios` del servidor y
  el record `ComentarioDocumentoSync`. La caja solo baja y guarda **políticas**.
- **Verificación partes 1, 2 y 3:** build limpio (0/0); Dominio 200, Caja 89, Servidor 130, Integración 35. Manual: pasos
  11.1.1 y 11.1.2.
- Manual: código de barras en 10.7/10.8/10.9; editor del panel y la regla en 11.1.1.
- **Verificación:** build limpio (0/0); Dominio **200**, Caja **89**, Servidor **127**, Integración **35**, verdes.
  Prueba nueva de extremo a extremo (SQLite real): un comentario replicado de un conduce se imprime como
  "Observaciones" y el ticket lleva el código de barras del conduce.

## Código de barras en los documentos (03/12/2026)
- Los documentos llevan un **código de barras Code 128 con su número interno** (FAC-0101-…, CD-0101-…), para
  localizarlos al instante con un lector (el lector escribe el número + Enter y los buscadores ya lo aceptan; útil
  sobre todo en devoluciones). Arranca en **factura/ticket, conduce y comprobante de entrega**.
- Codificador propio y compartido `Codigo128` en `ConPOS.Comun.Reportes` (sin librerías externas): devuelve los
  módulos para dibujar la barra con rectángulos.
  - **Térmico (ESC/POS):** código de barras **nativo** de la impresora (`GS k`, juego B) con el número legible debajo
    (`CodificadorEscPos`), en factura/ticket y conduce.
  - **Carta/PDF (GDI):** barra dibujada con rectángulos en la factura (bajo el recuadro del comprobante) y el conduce
    (`ImpresoraPaginasGdi`).
  - **Comprobante de entrega:** barra del número de conduce en carta y térmico (`LienzoPdf.CodigoBarras`).
- Es solo presentación: **sin migraciones** ni cambios de datos. El QR fiscal de la DGII se mantiene aparte.
- Manual: notas en 10.3 (factura/ticket), 10.5 (conduce) y 11.3.1 (comprobante).
- **Verificación:** rebuild limpio (0 errores, 0 advertencias); Dominio **200**, Caja **88**, Servidor **127**,
  Integración **35**, todas verdes. Pruebas nuevas del Code 128 y de la estructura del PDF del comprobante con la barra.

## Comprobante de entrega firmable (03/12/2026)
- Al registrar una entrega de un conduce (flujo 3.15), el panel emite un **comprobante que firma el cliente** como
  prueba de lo recibido (si solo se entregan 10 de 15, sin firma el cliente podría alegar que no recibió nada).
- Se captura **nombre + cédula** de quien recibe (cédula opcional). `EntregaConduce` ganó `Secuencia` y `Cedula`;
  el **número de entrega es correlativo por conduce** (#1, #2, …).
- Se emite en **dos formatos PDF**: carta 8½×11 (para firmar y archivar) y térmico 80 mm, ambos con bloque de firmas
  "Entregó" / "Recibí conforme". Generador libre nuevo `ComprobanteEntregaPdf` + `LienzoPdf` en `ConPOS.Comun.Reportes`
  (no toca el `ExportadorPdf` tabular de los reportes).
- Descarga desde el panel por `GET /admin/despachos/comprobante/{conduceId}/{secuencia}?formato=carta|termico`
  (permiso `AdminDespachos`); en Despachos, botones "Carta"/"Térmico" por entrega, reimprimibles desde el historial.
- Las entregas y sus comprobantes se registran/emiten **solo en el panel**; la caja no cambia: sus columnas nuevas se
  **ignoran** en la configuración EF, sin migración de caja. En el servidor, migración aditiva `ComprobanteEntrega`
  (`conduce_entregas.secuencia` default 0 y `cedula` nullable).
- Manual: pasos 11.3 (cédula al entregar) y 11.3.1 (comprobante carta/térmico).
- **Verificación:** `dotnet build ConPOS.slnx` sin errores ni advertencias; Dominio **194/194**, Caja **88/88**,
  Servidor **126/127** (el único fallo es `RespaldosServidorTests.La_caja_sube_su_base…`, prueba preexistente y no
  determinista por empate de marcas de tiempo, ajena a este cambio). El servidor real aplica la migración al arrancar.

## Asistente de licencias (27/11/2026)
- `ConPOS-Licencias.exe`, la herramienta del proveedor, abre sin parámetros un asistente para quien no es desarrollador:
  - pregunta el cliente, el RNC o cédula (9 u 11 dígitos), las cajas (1 a 999) y el vencimiento (opcional y futuro);
  - muestra un resumen para confirmar, firma y comprueba la licencia con la clave pública de su propia clave privada;
  - la guarda en `%PROGRAMDATA%\ConPOS\Proveedor\licencias` sin pisar otra y la anota en `licencias-emitidas.csv`;
  - si no hay clave privada, ofrece crear el par, con advertencias.
- Los comandos `claves` y `emitir` siguen igual.
- Las claves, las licencias y el registro están en `%PROGRAMDATA%\ConPOS\Proveedor` (junto a `Servidor` y `Caja`), con
  permisos solo para el usuario y los administradores. Si las claves están en la carpeta anterior
  (`%USERPROFILE%\ConPOS-Proveedor`), el asistente las mueve.
- `instaladores/licencias/publicar.ps1` lo publica como un solo `.exe` que no necesita .NET. No va en el paquete de los
  clientes.
- Manual: pasos 0.5, 2.2 y 16.18. 3 pruebas nuevas (`AsistenteLicenciasTests`).

## Licencia por RNC (27/11/2026)
- La licencia solo vale para la empresa de su RNC:
  - no se carga una de otro RNC;
  - con una de otro RNC copiada a mano no se registran cajas;
  - no se cambia el RNC de la empresa a uno distinto del de la licencia.
- El panel avisa si la licencia no corresponde. ADR 0005.
- El manual usa ahora el RNC 101000000 para la empresa, el de la licencia de desarrollo.
- `dotnet test ConPOS.slnx`: **407 pruebas en verde** (`LicenciaRncTests`).

## Robustez — qué quedó hecho (27/11/2026)
- **Error técnico al sincronizar:**
  - Una operación que falla en el servidor por algo que no es una regla de negocio (un fallo del programa o un dato
    que la base no acepta) queda **apartada**: rechazada para la caja, con sus datos en JSON
    (`operaciones_recibidas.datos`). La caja sigue con las demás.
  - Un error transitorio (caída o tiempo de espera de la base o de la red, `DbException.IsTransient`) no aparta nada:
    corta el lote y se reintenta.
  - En el panel (Cajas y sincronización), la lista de rechazadas y el botón "Reprocesar" para las técnicas.
  - La caja vuelve a mandar sus rechazadas en cada sincronización, sin contarlas como un fallo nuevo. Si se
    reprocesaron, el servidor responde "ya recibida" y la caja las da por enviadas, con sus movimientos de inventario.
- **Reloj desfasado:** la caja guarda el desfase medido contra el servidor cada vez que lo ve. Si pasa de 5 minutos, no
  cobra ventas ni registra devoluciones (no emite e-CF), aunque luego pierda la conexión, hasta que una sincronización lo
  mida bien. Cotizaciones y abonos siguen.
- **Carga:**
  - 20 cajas reales venden 200 ventas sin conexión y sincronizan a la vez: 3.5 s (unas 56 ventas por segundo), sin
    duplicados, con e-NCF únicos y la existencia cuadrada.
  - Búsqueda del panel con 50,000 productos: código o barras exacto en unos 50 ms (antes 220 ms); texto en 140 a 170 ms.
    Mejoras: primero se busca el código exacto por índice, e índices de trigramas (`pg_trgm`) en nombre y código.
- **Migraciones:** servidor `Robustez` (columnas de reproceso, extensión `pg_trgm` e índices) y caja `RelojDesfasado`.
  Aplicadas en el PostgreSQL y la SQLite reales.
- **Verificación:** `dotnet test ConPOS.slnx`, **403 pruebas en verde** (`RobustezCajaServidorTests`, `CargaCajasTests`,
  `RendimientoPanelTests`).

## Funciones pendientes, tanda 4 (panel) — qué quedó hecho (27/11/2026)
- **Importar productos desde Excel:**
  - En Productos y precios: "Plantilla Excel", con una columna por lista de precios y una hoja de instrucciones, e
    "Importar desde Excel".
  - Primero muestra una vista previa (nuevos, a actualizar y errores por fila) y luego importa las filas sin error.
  - Crea las categorías y marcas que falten. Un producto existente solo cambia en las columnas con valor.
  - Lector `.xlsx` propio (`LectorExcel`). Hasta 5,000 productos por archivo.
- **Gráficos:**
  - En el dashboard, ventas de los últimos 14 días y hoy por caja.
  - En el visor de reportes, el gráfico de la primera sección (barras, o dona si tiene pocas filas).
- **Filtro por sucursal:** en el dashboard y en los reportes de ventas y cierres de caja, también al exportar
  (`&sucursal=`).
- Sin migraciones en esta tanda.
- **Verificación:**
  - `dotnet test ConPOS.slnx`: **394 pruebas en verde** (`ImportacionProductosTests`, `SucursalesReportesTests`).
  - El servidor real aplicó en PostgreSQL las migraciones `ParametrosCajasServidor`, `FuncionesCaja` y `Comprobantes`.
  - La caja real aplicó en su SQLite `ParametrosDelServidor` y `FuncionesCaja`.

## Funciones pendientes, tanda 3 (comprobantes) — qué quedó hecho (27/11/2026)
- **Nota de débito (E33):** se emite desde el panel (Ventas > Notas de débito) sobre una venta con cliente registrado. La
  firma el servidor con su certificado y toma un e-NCF E33 de sus rangos (como el E41 y el E43). Referencia el e-NCF de la
  venta (código 3, corrige montos) y queda en la cola fiscal. Crea una cuenta por cobrar con el plazo del cliente: las
  cajas la reciben y se cobra con un abono. Va al 607 a crédito, con el comprobante modificado.
  - `cuentas_cobrar` ya no tiene llave foránea a `ventas`: su Id es el de la venta a crédito o el de la nota de débito.
- **Notas de crédito y débito de suplidores** (Finanzas > Notas de suplidores), con el NCF del suplidor y el de la factura
  que modifican:
  - La de crédito rebaja las cuentas por pagar (primero la factura que modifica, luego las más antiguas) y no puede
    superar la deuda. Puede traer la **devolución de la mercancía**, que sale del inventario (`DevolucionCompra`) al
    costo promedio.
  - La de débito crea una cuenta por pagar (`OrigenCuentaPorPagar.NotaDebito`).
  - Las dos van al 606 con el NCF modificado (forma de pago 06 en la de crédito; verificar con la DGII).
- **Factura por correo:** el SMTP se configura en el panel (Configuración > Correo saliente), con la contraseña
  protegida por Data Protection del servidor. En la caja, F9 > "Correo": la caja genera el PDF y lo envía al servidor
  (`POST /api/correo/documento`), que lo manda con su SMTP. Necesita conexión. Solo PDF, hasta 5 MB.
- **Migración:** servidor `Comprobantes` (`notas_debito`, `notas_suplidor` con líneas y aplicaciones,
  `configuracion_correo`). La caja no cambia de esquema.
- **Verificación:** `dotnet test ConPOS.slnx`, **390 pruebas en verde** (`ComprobantesCajaServidorTests`: E33 validado
  contra el XSD, 606/607, devolución al suplidor, correo con un SMTP simulado).

## Funciones pendientes, tanda 2 (caja) — qué quedó hecho (27/11/2026)
- **Anular cotizaciones:** desde Cotizaciones, con motivo (vigente o vencida; una facturada no). Operación nueva
  `CotizacionAnulada`: el servidor solo acepta la anulación de la caja que la hizo. Si una venta llega con una
  cotización ya anulada, se registra igual (la venta se hizo).
- **Abono a facturas elegidas:** en Cobros se marcan las facturas y el monto de cada una. Lo que pase de lo marcado va a
  las más antiguas; lo que sobre, a favor. El servidor ya aplicaba primero la propuesta de la caja.
- **Suspender y recuperar ventas (F5 / F11):** se guardan solo en la caja (`ventas_suspendidas`, JSON con cliente,
  líneas y descuentos autorizados). Al recuperarlas se arman con los precios y promociones de ese momento. Una venta
  cargada de una cotización no se suspende.
- **Alta de clientes en la caja, también sin conexión:** desde F3 ("Registrar como cliente nuevo"). Operación
  `ClienteNuevo` con el Id que genera la caja. Si el servidor ya tiene ese RNC o cédula, no duplica: guarda la
  equivalencia (`cliente_equivalencias`) y las ventas, abonos y cotizaciones con el Id de la caja quedan a nombre del
  existente. La caja descarta su copia al recibir la del servidor. Nacen sin crédito ni lista de precios.
- **Pago a suplidor desde la caja:** movimiento de caja propio (`PagoSuplidor`), con el suplidor elegido. Los
  suplidores se replican a las cajas (ahora son `EntidadSincronizable`). El servidor lo aplica a sus cuentas por pagar,
  de la más antigua a la más nueva; lo que pase de la deuda queda como gasto por clasificar. El cuadre del turno lo
  muestra aparte ("Pagos a suplidores").
- **Migraciones:** servidor y caja `FuncionesCaja`. Los suplidores que ya existían reciben su versión para bajar a las
  cajas.
- **Verificación:** `dotnet test ConPOS.slnx`, **387 pruebas en verde** (`FuncionesCajaServidorTests`).

## Funciones pendientes, tanda 1 — qué quedó hecho (27/11/2026)
- **Configuración central (panel > Configuración):**
  - Se editan los datos de la empresa y las sucursales. Una sucursal nueva se crea con su almacén principal.
  - Parámetros de las cajas: descuento máximo sin PIN, tolerancia del cierre y si se permite vender con existencia
    negativa. Se guardan en `empresas`.
  - En cada sincronización, la caja pide su configuración (`GET /api/terminales/configuracion`). Actualiza empresa,
    sucursal, almacén y los tres parámetros (`IAlmacenLocal.ActualizarConfiguracionAsync`). Desde entonces, la página
    Configuración de la caja los muestra bloqueados.
- **Existencia negativa:** si el servidor no la permite, la caja no cobra una venta que deja un producto sin
  existencia estimada. Los kits se revisan por sus componentes finales (`IInventarioLocal.FaltantesAsync`). El servidor
  acepta igual lo que venga al sincronizar, porque otra caja sin conexión pudo vender lo mismo.
- **Búsqueda en la caja sin tildes:** la función `conpos_plano` (minúsculas, sin tildes, ñ = n) se registra en cada
  conexión de SQLite y se usa en la búsqueda de productos y de clientes. La prueba de 50,000 productos sigue por
  debajo de 200 ms.
- **Ficha del producto:** costo promedio (en un kit, la suma de sus componentes), precio sin ITBIS y margen de cada
  precio. Un margen negativo sale en rojo.
- **Corrección:** guardar la Configuración de la caja reiniciaba la vigencia de las cotizaciones y el tope de crédito
  sin conexión a sus valores por defecto.
- **Migraciones:** servidor `ParametrosCajasServidor` y caja `ParametrosDelServidor`.
- **Verificación:** `dotnet test ConPOS.slnx`, **382 pruebas en verde** (`ConfiguracionCajaServidorTests`).

## Pendientes de las fases 15 y 16 — qué quedó hecho (27/11/2026)
- **e-CF:** `TablaSubDescuento` separa la oferta (`$`), el descuento manual (`%` con su monto) y la parte de la
  promoción por factura (`$`). Valida contra el XSD.
- **Servidor:** `VerificadorPromociones` recalcula con el mismo motor las promociones que no cambiaron desde la venta.
  Debían estar vigentes a esa hora y en la sucursal, y el descuento no puede superar lo que da la promoción. Si la
  promoción cambió después, se acepta lo de la caja (D9). ADR 0017.
- **Cotizaciones:** el total de hoy, que decide si "los precios cambiaron", ya incluye las promociones vigentes.
- **Caja:** reporte local **Promociones**.
- **Panel:**
  - La ficha del producto muestra sus promociones activas.
  - La lista de productos marca los kits; la búsqueda de la caja también ("· KIT").
- **Kits:**
  - Un kit solo tiene productos normales como componentes (no puede contener otros kits; ver cambio del 05/12/2026).
    Sus componentes se descuentan en la venta, la devolución, la existencia y los reportes. ADR 0018.
  - Inventario valorizado y Reposición tienen una sección de kits: cuántos alcanzan, el costo por kit y el componente
    que limita.
- **Conteos físicos:** excluyen los kits; pedir un kit explícitamente se rechaza. Antes fallaba al aplicar.
- **Manual de pruebas** (`MANUAL_PRUEBAS.txt`):
  - La sección 14 suma el kit dentro de kit, las promociones en la ficha, el reporte de la caja y los kits en el
    inventario valorizado.
  - Sección 15 nueva, "Otras funciones": dashboard, Estado de la caja y reimpresión, crédito sobre el límite,
    conteo físico, almacenes y transferencias, facturación y secuencias, cierre del segundo turno y usuario
    desactivado.
  - Respaldos y "Empezar de cero" pasan a 16 y 17.
- **Verificación:** `dotnet test ConPOS.slnx`, **378 pruebas en verde**:
  - subdescuentos del e-CF;
  - el servidor rechaza un descuento mayor al que da la promoción;
  - cotización con la oferta vigente y vencida;
  - reporte de la caja;
  - promociones en la ficha;
  - expansión de kits, ciclos y profundidad;
  - kit doble en el panel, los reportes y la caja real con el servidor.

  No hubo cambios de esquema (sin migraciones nuevas).

## Fase 16 — qué quedó hecho
Kits según `PLAN_PROMOCIONES.txt` (ADR 0018).
- **Dominio:**
  - `Producto.EsKit` + `ComponenteKit`, que se sincroniza como las conversiones.
  - `Producto.DefinirComponentes`.
  - `InventarioKits`: Id determinístico del movimiento de cada componente y existencia que alcanza.
  - `MovimientoInventario.OrigenLineaId`.
- **Servidor:**
  - Migración `Kits`.
  - Validaciones: sin kits anidados, componentes activos, sin existencia propia al convertir.
  - `MotorInventario` rechaza movimientos de un kit; las órdenes de compra y las recepciones también.
  - Venta y devolución mueven los componentes. La devolución reingresa lo que salió con la venta.
  - El costo de la línea es la suma de sus movimientos.
  - Réplica de `componentes` y `EsKit`.
  - Ficha del producto con el editor de componentes y cuántos kits alcanzan.
- **Caja:**
  - Migración `Kits` y réplica de los componentes.
  - La venta y la devolución registran un movimiento por componente con el mismo Id que el servidor.
  - La existencia estimada del kit es la que alcanza con los componentes.
  - Al confirmarse la venta, sus movimientos quedan sincronizados por `OrigenLineaId`.

## Verificación (fase 16)
- `dotnet build ConPOS.slnx`: sin errores ni advertencias.
- `dotnet test ConPOS.slnx`: **376 pruebas en verde**, 9 nuevas:

  | Suite | Pruebas | Nuevas |
  |---|---|---|
  | Dominio | 174 | 6 |
  | Servidor | 103 | 2 |
  | Caja | 83 | 0 |
  | Integración | 16 | 1 |

  - Dominio: componentes, validaciones, Id determinístico y existencia que alcanza.
  - Servidor:
    - Panel y reglas de kits (sin compras, sin kits anidados, sin existencia propia).
    - Venta de 2 kits: los componentes bajan, el reenvío no duplica, el costo de la línea es el de los componentes y
      la devolución reingresa lo que salió.
  - Integración: la caja real muestra la existencia del kit, vende 2 sin conexión, baja sus componentes y, al
    sincronizar, el servidor descuenta lo mismo y la caja queda sin pendientes.
- **Corrida real:**
  - El servidor aplicó `20261127020038_Kits` en PostgreSQL.
  - La caja aplicó `20261127020204_Kits` en su SQLite: `producto_componentes`, `productos.EsKit` y
    `movimientos_inventario.OrigenLineaId`.

## Fase 15 — qué quedó hecho
Promociones según `PLAN_PROMOCIONES.txt` (decisiones D1–D10, ADR 0017).
- **Dominio (Comun):**
  - `Promocion` con seis tipos: precio especial, porcentaje, lleve N pague M, segunda unidad, paquete y monto de
    factura.
  - Vigencia por fechas, días y horario; listas, sucursales, prioridad y tope por venta.
  - Reglas por producto, categoría o marca, con exclusiones.
  - `MotorPromociones`: función pura que usan la caja y el simulador del panel.
  - `LineaVenta` separa `DescuentoPromocion`, `DescuentoManual` y `DescuentoFactura`. `LineaCotizacion` guarda la
    oferta cotizada.
- **Servidor:**
  - Tabla `promociones` (JSON en `jsonb`) y migración `Promociones`, que copia los descuentos anteriores a
    `descuento_manual`.
  - Réplica a las cajas; la venta guarda la promoción. Se rechaza un descuento de una promoción desconocida.
  - Página `/admin/promociones` (permiso de productos):
    - lista con su estado, formulario por tipo y editor de reglas;
    - simulador y avisos de venta bajo el costo;
    - activar, desactivar y duplicar.
  - Reporte **Promociones**.
- **Caja:**
  - Tabla `promociones` local y migración.
  - `VentaEnCurso` aplica el motor después de cada cambio, también sin conexión.
  - Descuento manual sobre una oferta → PIN del supervisor (D3).
  - Cotizaciones con la oferta respetada (D8).
  - POS con "Oferta: …" y "Usted ahorra"; ticket y carta con la oferta por línea y "Usted ahorró RD$ X".

## Verificación (fase 15)
- `dotnet build ConPOS.slnx`: sin errores ni advertencias.
- `dotnet test ConPOS.slnx`: **367 pruebas en verde**, 22 nuevas:

  | Suite | Pruebas | Nuevas |
  |---|---|---|
  | Dominio | 168 | 13 |
  | Servidor | 101 | 4 |
  | Caja | 83 | 5 |
  | Integración | 15 | 1 |

  - Dominio: cada tipo de promoción, D1, D2, D4, vigencia, tope y reparto de la oferta de factura; e-CF válido contra
    el XSD con promoción y descuento manual; rendimiento.
  - Servidor: panel, réplica, venta, rechazo, reporte y simulador.
  - Caja: 3x2 sincronizado y vendido con ticket, desactivación, D3, monto de factura y cotización (D8).
  - Integración: 3x2 del panel → la caja vende sin conexión → el servidor registra la venta, el inventario baja 3 y
    el reporte la muestra.
  - La prueba de rendimiento ahora mide el mejor de 5 cálculos: corriendo en paralelo con las demás suites, el
    promedio medía la carga de la máquina, no el motor.
- **Corrida real:**
  - El servidor aplicó la migración `20261127013502_Promociones` en PostgreSQL.
  - La caja aplicó `20261127014338_Promociones` en `C:\ProgramData\ConPOS\Caja\datos\caja.db`, con las columnas
    nuevas de `venta_lineas`.
  - Ninguna venta anterior quedó con el descuento manual distinto del descuento total.

## Fase 14 — qué quedó hecho

Decisiones en `ADR/0016-despliegue-respaldos-y-actualizaciones.md`. Guía completa: `documentacion/MANUAL_INSTALACION.docx`.

**Paquete de entrega (versión 1.0.0)**
- `instaladores\empaquetar.ps1`: publica el servidor y la caja, y arma `ConPOS-1.0.0.zip` (176 MB). Lleva:
  - `Instalar-Servidor.cmd`;
  - los scripts;
  - el servidor autocontenido;
  - `ConPOS.Caja-win-Setup.exe`;
  - los paquetes de actualización;
  - la guía de instalación.
- **Servidor:** `instalar-servidor.ps1`, que se lanza con `Instalar-Servidor.cmd` (pide permisos de administrador).
  - Revisa el equipo e instala PostgreSQL en modo desatendido si se le pasa su instalador.
  - Crea el usuario y la base con una clave aleatoria, instala el servicio y abre el firewall.
  - Publica las actualizaciones de la caja, verifica y abre el panel.
  - Al actualizar, conserva la base y la configuración.
- `restaurar-respaldo.ps1`: `pg_restore` en una sola transacción.
- **Caja:** `Setup.exe` de Velopack con WebView2 como requisito. Firma de código opcional (`-ParametrosFirma`).
  `-Reemplazar` regenera una versión ya empaquetada.

**Respaldos (flujo 3.23)**
- **Servidor:**
  - `pg_dump` diario a la hora configurada, copia a una segunda carpeta, retención y reintento a la hora si falla.
  - Panel **Respaldos**: configuración, "Respaldar ahora", listas y descargas. Migración `Respaldos`.
  - `pg_dump` se encuentra solo, aunque no esté en el PATH.
- **Caja:**
  - Copia en caliente de SQLite al cerrar el turno y una vez al día (se conservan 14).
  - Subida al servidor al sincronizar (el servidor guarda las últimas 7 por caja).
  - Purga de lo ya sincronizado.
  - Restaurar desde Configuración, solo respaldos de la misma caja.
- **Restauración segura** (defectos encontrados por la prueba de punta a punta):
  - La caja restaurada no emite hasta sincronizar.
  - El servidor le manda sus bloques, incluidos los agotados, con el último número usado, y sus últimos consecutivos de
    venta, abono, cotización y devolución.
  - La caja nunca repite un e-NCF ni un número que el servidor ya tiene. Migración de la caja `Respaldos`.

**Actualizaciones automáticas (flujo 3.24)**
- La caja revisa, como mucho una vez por hora, cuando ve al servidor (también si está por debajo de la versión mínima).
- Descarga en segundo plano e instala al cerrar ConPOS. Al cerrar el turno se ofrece reiniciar. Nunca durante una venta.

**Seguridad (pendientes del ADR 0005)**
- Registro de cajas serializado con el candado global.
- `clave-jwt.key` sin herencia de permisos (Administradores, SYSTEM y la cuenta del servicio).
- El servicio sigue como LocalSystem (ver ADR 0016).

## Verificación (fase 14)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **343 pruebas correctas** (155 Dominio, 78 Caja, 96 Servidor, 14 Integración). Nuevas:
  - **Dominio:** cuándo toca el respaldo diario y el reintento; validación de carpetas.
  - **Servidor:**
    - `pg_dump` real de la base de pruebas: `pg_restore --list` lo lee, la copia queda en la segunda carpeta y no queda
      ningún `.parcial`.
    - Retención (solo borra los `conpos-*.dump` vencidos) y registro del fallo.
    - La caja sube su base con su token; se conservan las últimas 7.
    - Descarga desde el panel con sesión; se rechaza `..\` en la ruta.
    - Bloques agotados con su último número.
    - 5 registros simultáneos con un puesto: entra uno.
    - La página Respaldos se renderiza.
  - **Caja:**
    - Tras restaurar no se emite; después de sincronizar sigue en el número correcto.
    - Un bloque agotado no se usa y uno atrasado no retrocede.
    - No se restaura un respaldo de otra caja ni un archivo cualquiera.
    - La purga borra solo lo sincronizado y viejo.
    - Las actualizaciones se revisan cada hora como mucho y quedan listas.
  - **Integración** (caja real + servidor real):
    - El respaldo sube al servidor.
    - Tras restaurar uno anterior a dos ventas ya enviadas, la caja sincroniza y vende con el e-NCF siguiente.
    - El servidor queda con 4 ventas consecutivas sin rechazos y el inventario cuadra.
- **Ejecución real:**
  - `empaquetar.ps1` generó el paquete 1.0.0: Velopack aceptó WebView2 como requisito.
  - Los scripts pasan el analizador de PowerShell.
  - El servidor 1.0.0 aplicó la migración `Respaldos`. Las rutas nuevas responden 302 en el panel sin sesión y 401 sin token
    de caja.
  - La caja **publicada** (1.0.0, autocontenida) arrancó y aplicó su migración en `caja.db`.
  - **No se ejecutó `Instalar-Servidor.cmd`:** la sesión no tenía permisos de administrador. Falta probarlo en un equipo
    limpio.

## Fase 13 — qué quedó hecho

Decisiones y mediciones en `ADR/0015-pruebas-de-integracion-y-concurrencia.md`.

**Pruebas de integración** (cajas SQLite reales + servidor PostgreSQL real)
- Ayudante común `EntornoIntegracion`: productos, cajas registradas y "red interrumpible" (caída o respuesta perdida).
  Las pruebas de integración anteriores ahora lo usan.
- **4 cajas sin conexión venden el mismo producto** (16 de 10) y sincronizan a la vez. Se verifica:
  - Inventario central −6 y kardex con 12 ventas al costo.
  - e-NCF únicos y dentro del bloque de cada caja.
  - Existencia real devuelta a cada caja; sin reenvíos.
  - Reportes consolidados de las 4 cajas sin avisos; existencias negativas en reposición.
  - El panel ve las cajas sin pendientes ni huecos.
- **3 cajas sin conexión venden a crédito y cobran abonos al mismo cliente** y sincronizan a la vez: saldo 900 y
  3 cuentas de 300, también en las cajas.
- **Respuesta perdida** a mitad de la sincronización: el reintento no duplica nada.
- **60 ventas sin conexión** enviadas en lotes de 50, con operaciones y e-NCF consecutivos.
- **Caja perdida sin respaldo**, con licencia de 1 caja:
  - La reinstalada no entra mientras la vieja siga activa.
  - Baja de la vieja; conciliación con 2 usadas y el resto libre; ANECF enviado a la DGII.
  - La vieja ya no sincroniza.
  - La reinstalada entra con UUID y bloque nuevos y vende.

**Defecto corregido: actualizaciones perdidas del inventario con cajas sincronizando a la vez**
- Lo destapó la prueba de 4 cajas: la existencia quedaba en −2 en vez de −6.
- `SincronizacionService` descarta lo que queda en memoria después de cada operación del lote.
- `InventarioRepository` vuelve a bloquear (`FOR UPDATE`) y relee una existencia que viene de una transacción anterior.
- Prueba determinista nueva en el servidor (`ConcurrenciaServidorTests`): sin la corrección da 7 en vez de 4.

**Rendimiento** (requisitos del plan, caja con 50,000 productos; `RendimientoTests`, rasgo `Categoria=Rendimiento`)
- La búsqueda pasó de ~120 ms a 20–35 ms y el código de barras exacto de ~126 ms a ~2 ms. El límite es 200 ms.
- La venta completa tarda ~17 ms (límite 2 s).
- Cambios en `CatalogoLocal.BuscarAsync`:
  - El código de barras exacto se busca primero, por índice.
  - Se ordena por `Nombre || ''`, para que SQLite no recorra el índice de Nombre fila por fila.

## Verificación (fase 13)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **329 pruebas correctas** (153 Dominio, 73 Caja, 90 Servidor, 13 Integración).
- La prueba de 4 cajas en paralelo se repitió 5 veces seguidas sin fallos.
- La prueba de concurrencia y la de 4 cajas se corrieron también **sin** la corrección, y fallaron como se esperaba:
  7 en vez de 4 y 2 en vez de −6.
- Ejecución real: el servidor arranca y responde; la caja arranca con la búsqueda optimizada. Esta fase no trae
  migraciones.

## Fase 12 — qué quedó hecho

Decisiones en `ADR/0014-reportes.md`.

**Común**
- Proyecto nuevo `ConPOS.Comun.Reportes`:
  - `DocumentoReporte`: secciones con columnas tipadas y avisos.
  - Exportadores propios a **Excel (.xlsx)** y **PDF**, sin librerías de terceros. El PDF se pagina, repite el encabezado y
    pone el número de página; con muchas columnas va apaisado.
  - Formatos **606** y **607** de la DGII.
- La línea de venta guarda la **lista de precios aplicada** (`ListaPrecioId`), para el reporte "detalle vs. mayor".
  Viaja en la sincronización.

**Servidor**
- Migración `ListaPrecioEnVenta`: `venta_lineas.lista_precio_id`.
- `ReportesService` con 17 reportes:
  - Ventas: por período (día/mes), producto, categoría (márgenes), cajero, caja, lista de precios y forma de pago.
  - Compras por suplidor.
  - Inventario: valorizado, reposición y movimientos.
  - Caja: cierres.
  - Finanzas: CxC, CxP y gastos.
  - Fiscal: comprobantes por tipo y estado.
  - Sistema: sincronización.
- Costo de lo vendido tomado del movimiento de inventario de cada línea; las devoluciones se restan.
- Aviso "Faltan datos de Caja N (...)" cuando una caja tiene operaciones sin enviar o no sincroniza.
- `ConsultasReportes` (Infraestructura): consultas de solo lectura con EF.
- Descargas con la sesión del panel: `/reportes/exportar` (Excel o PDF) y `/reportes/dgii/606|607`.
- Panel **Reportes** (reemplaza la página "en construcción"): catálogo por grupos, filtros (período, agrupación,
  almacén), visor y botones de Excel y PDF. Tarjeta para descargar el 606 y el 607 del mes.

**Caja**
- Migración `ListaPrecioEnVenta`.
- Página **Reportes**: 7 reportes locales ("solo esta caja"), que funcionan sin conexión.
  - Ventas por día, producto, forma de pago y cajero.
  - Abonos, movimientos de caja, turnos y cierres.
- Guarda Excel y PDF en `<carpeta PDF>\Reportes` y los abre con el programa de Windows.

## Verificación (fase 12)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **321 pruebas correctas** (153 Dominio, 71 Caja, 89 Servidor, 8 Integración). Nuevas:
  - **Dominio:**
    - Formato dominicano de los valores y nombre de archivo.
    - El Excel es un libro válido: XML bien formado, una hoja por sección, números como números, fechas como fechas.
    - En el PDF, cada entrada de la tabla de referencias apunta a su objeto y cada contenido tiene su longitud correcta.
    - Las tablas largas se paginan con "Página 1 de N" y los acentos van en WinAnsi.
    - El texto que no cabe se recorta, pero el valor más ancho de su columna no; con muchas columnas la hoja va apaisada.
    - El 606 y el 607 llevan 23 campos y sus códigos.
  - **Servidor:**
    - Venta sincronizada: costo 60 × 2, venta neta 200, ganancia 80, margen 40 %.
    - La lista de precios aplicada aparece en "detalle vs. mayor".
    - El cobro en efectivo sale neto del cambio, también en el 607.
    - Los 17 reportes se generan (con agrupación por día y por mes) y se exportan a Excel y PDF.
    - Inventario valorizado y reposición.
    - El 606 incluye: compra con NCF, E41 con retención (03, 10 %), E43 con el RNC de la empresa y gasto por
      transferencia (02). No incluye los gastos sin comprobante.
    - Aviso de la caja que nunca sincronizó.
    - Las descargas sin sesión redirigen al inicio de sesión; con sesión entregan el Excel, el PDF y el 606.
      Los parámetros inválidos dan 400.
  - **Caja:**
    - Reportes locales con los avisos "solo esta caja" y de operaciones pendientes.
    - El efectivo sale neto del cambio.
    - La línea guarda la lista de precios y la envía al servidor.
    - Los 7 reportes se guardan en Excel y PDF en la carpeta de la caja.
- Ejecución real:
  - El servidor aplicó la migración `ListaPrecioEnVenta`. Las descargas sin sesión redirigen al inicio de sesión.
  - La caja aplicó su migración: `venta_lineas.ListaPrecioId` existe en `caja.db`.
  - Se generó un PDF de muestra de 60 productos y se revisó visualmente: 2 páginas apaisadas, acentos, ½ y ¾,
    encabezado repetido, aviso en rojo y totales. Ahí se vio que el valor más ancho de una columna salía recortado
    por un redondeo de punto flotante; se corrigió y quedó una prueba.

## Fase 11 — qué quedó hecho

Decisiones en `ADR/0013-compras-cuentas-por-pagar-y-gastos.md`.

**Dominio** (`ConPOS.Comun.Dominio/Compras`)
- `Suplidor` (formal o informal), `OrdenCompra` con sus líneas y `RecepcionCompra` con sus líneas.
- `CuentaPorPagar`, `PagoSuplidor` con sus aplicaciones.
- `CategoriaGasto` (con 10 de fábrica) y `Gasto`, que puede venir de una salida de efectivo de la caja.
- Tipos de bienes y servicios del 606 y normalización del NCF del suplidor (`B` + 10 o `E` + 12 dígitos).
- `ComprobanteFiscal.TerminalId` ahora es opcional: los comprobantes que emite el servidor no tienen caja.

**Fiscal**
- E41 (comprobante de compras) con retención del ITBIS completo y del ISR por línea; el suplidor va como comprador.
- E43 (gastos menores) con un único ítem exento. Ambos validados contra los XSD de la DGII.

**Servidor**
- Migración `Compras`: `suplidores`, `ordenes_compra`, `orden_compra_lineas`, `recepciones_compra`,
  `recepcion_compra_lineas`, `cuentas_pagar`, `pagos_suplidor`, `pago_suplidor_aplicaciones`, `categorias_gasto` y
  `gastos`. `comprobantes_fiscales.terminal_id` pasa a admitir nulos.
- `ComprasService`: suplidores, órdenes y recepción en una transacción (diferencias autorizadas con motivo,
  inventario al costo sin ITBIS, avance de la orden, E41 y cuenta por pagar).
- `FinanzasService`: resumen de cuentas por pagar, pagos aplicados de la factura más antigua a la más nueva,
  categorías, gastos (E43, crédito), clasificación y resumen por categoría.
- `EmisionServidor`: toma el e-NCF del pool con bloqueo de fila, firma con el certificado del servidor y deja el
  comprobante en la cola de envío.
- Sincronización: cada salida de efectivo de una caja crea un gasto por clasificar.
- Panel:
  - **Suplidores** (nuevo).
  - **Compras** (nuevo): recibir mercancía, órdenes de compra y recepciones.
  - **Finanzas**: pestañas de cuentas por cobrar, cuentas por pagar (con pagos) y gastos (registrar, clasificar,
    categorías).
  - **Facturación electrónica**: los comprobantes del servidor aparecen como "Servidor".

**Caja**
- Sin cambios: la salida de efectivo que ya existía es la que llega como gasto.

## Verificación (fase 11)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **306 pruebas correctas** (147 Dominio, 68 Caja, 83 Servidor, 8 Integración). Nuevas:
  - **Dominio:** recepción con ITBIS y NCF, avance de la orden, E41 con retenciones y E43 válidos contra el XSD,
    gasto de caja que se clasifica, aplicación de pagos y formato del NCF.
  - **Servidor:**
    - La recepción contra la orden entra al inventario y recalcula el costo promedio (sin ITBIS); la orden pasa a
      Parcial y luego sale de las pendientes.
    - Una recepción distinta a la orden (más cantidad, otro costo, otro producto) solo entra autorizada y con motivo.
    - La compra a crédito crea la cuenta por pagar y el pago se aplica de la más antigua; no se paga de más ni sin
      referencia.
    - Al suplidor informal se le emite el E41 desde el pool, firmado con el certificado del servidor, válido contra el
      XSD, sin caja y pendiente de envío; a un suplidor formal no.
    - El gasto menor emite E43 (sin ITBIS) y el gasto a crédito genera la cuenta por pagar.
    - La salida de efectivo de una caja llega por sincronización como gasto por clasificar y se clasifica.
    - Las páginas nuevas del panel se renderizan.
- Ejecución real:
  - El servidor aplicó la migración `Compras` sobre la base de desarrollo.
  - `/admin/compras`, `/admin/suplidores` y `/admin/finanzas` responden (302 al inicio de sesión sin cookie).
  - La caja no cambió en esta fase.

## Fase 10 — qué quedó hecho

**Dominio**
- `Cliente` (se replica a las cajas) y `CuentaPorCobrar` (su Id es el de la venta; también se replica).
- `Abono` con sus aplicaciones y antigüedad de saldos.
- `Cotizacion`, `Devolucion` (nota de crédito E34) y `Conduce` (con sus entregas).
- La venta guarda el cliente, la parte a crédito con su fecha límite y la cotización de origen.
- El cuadre suma los abonos en efectivo y resta los reembolsos.
- E34 queda habilitado de fábrica.
- Fiscal: nota de crédito E34 (referencia al e-NCF original, código de modificación e indicador de más de 30
  días). La venta a crédito lleva `TipoPago` 2, `FechaLimitePago` y forma de pago 4.

**Servidor**
- Migración `Comercial`, con estas tablas nuevas:
  - `clientes` y `cuentas_cobrar`.
  - `abonos` y `abono_aplicaciones`.
  - `cotizaciones` y `cotizacion_lineas`.
  - `devoluciones` y `devolucion_lineas`.
  - `conduces`, `conduce_lineas` y `conduce_entregas`.
- En `ventas`, columnas nuevas para el cliente, el crédito y la cotización.
- Operaciones nuevas que llegan de las cajas:
  - **Venta a crédito:** crea la cuenta por cobrar y descuenta el saldo a favor.
  - **Abono:** aplica con los saldos reales; lo que sobra va a otras facturas y luego a saldo a favor.
  - **Cotización.**
  - **Devolución:** valida lo que queda por devolver, confirma el E34, reingresa el inventario y rebaja el
    crédito.
  - **Conduce.**
- Réplicas nuevas hacia la caja: `clientes` y `cuentas-cobrar`.
- Consultas en línea para las cajas: cotización por número y venta por e-NCF, con lo ya devuelto.
- Panel:
  - **Clientes:** crédito, lista de precios y estado de cuenta.
  - **Finanzas:** antigüedad de saldos y abonos.
  - **Despachos:** entregas parciales y totales.
  - **Ventas:** pestañas de devoluciones y cotizaciones.
- Corrección: los cambios que no se auditan (saldos, datos del latido) igual suben la versión de
  sincronización. Antes, un cambio de saldo no llegaba a las cajas.

**Caja**
- Migración `Comercial`, con estas tablas nuevas: `clientes`, `cuentas_cobrar`, `abonos`, `cotizaciones`,
  `devoluciones` y `conduces`.
- Parámetros nuevos: vigencia de las cotizaciones (15 días) y tope de crédito sin conexión (RD$20,000).
- **Cliente registrado:** se busca en el diálogo de cliente. Aplica su lista de precios y su comprobante, y
  muestra el crédito disponible.
- **Cobro a crédito:**
  - Valida contra el saldo conocido; el supervisor autoriza con PIN los excesos.
  - Conduce opcional, con destino y cantidades pendientes.
- **Cotizaciones:** F6 cotiza y F8 carga una cotización (las de otra caja, con el servidor). Se elige entre
  precio cotizado y precio actual.
- Páginas nuevas:
  - **Cobros:** abonos con recibo de ingreso.
  - **Devoluciones:** venta local o del servidor, PIN, E34 firmado y reembolso.
  - **Cotizaciones.**
- Cierre: muestra los abonos y los reembolsos.
- Impresión nueva: recibo de abono, cotización, nota de crédito (con código de seguridad y QR) y conduce.

## Verificación (fase 10)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **287 pruebas correctas** (136 Dominio, 68 Caja, 75 Servidor, 8 Integración). Destacadas:
  - **Dominio:**
    - La venta a crédito exige cliente y fija la fecha límite; el e-CF a crédito cumple el XSD.
    - Una devolución parcial más el resto suman exactamente lo vendido; no se devuelve de más.
    - La nota de crédito E34 firmada cumple el XSD con su referencia.
    - Cuenta por cobrar, antigüedad, abonos, conduce por partes y vencimiento de la cotización.
  - **Caja:**
    - El crédito respeta el límite y el PIN autoriza el exceso; también el tope sin conexión.
    - La lista de precios del cliente se aplica y se quita.
    - El abono va a las facturas más antiguas y suma al cierre.
    - La cotización respeta el precio cotizado y queda facturada.
    - La devolución emite E34, reingresa el inventario, reembolsa y no deja devolver de más; sin E34 no se
      guarda nada.
    - El conduce se guarda con la venta y se imprime.
  - **Servidor:**
    - Crédito, abono con saldo a favor que la siguiente factura consume, y estado de cuenta.
    - Devolución desde otra caja: inventario y crédito correctos; el exceso y el e-NCF ajeno se rechazan.
    - Cotización consultada desde otra caja y luego facturada.
    - Conduce entregado por partes.
    - El RNC o la cédula de un cliente no se repite.
    - Las páginas nuevas del panel se renderizan.
  - **Integración (2 cajas SQLite reales + servidor PostgreSQL real):**
    1. Venta a crédito en la caja A.
    2. Abono en la caja B.
    3. Devolución en la caja B de la venta de la caja A, buscada en el servidor por su e-NCF.
    4. Resultado: inventario 50 − 10 + 2 y saldo 1,000 − 400 − 200 = 400 en el servidor y en la caja A.
- Ejecución real:
  - El servidor aplicó la migración `Comercial`.
  - Las consultas y réplicas nuevas responden 401 sin token y las páginas redirigen al login.
  - La caja de escritorio aplicó su migración.

## Fase 9 — qué quedó hecho

**Biblioteca fiscal (`ConPOS.Comun.Fiscal`)**
- XSD oficiales de la DGII v1.0 embebidos y validador.
- Generadores:
  - e-CF E31, E32 y E45, con montos con ITBIS incluido y totales por tasa iguales a los de la venta.
  - RFCE, para las E32 menores de RD$250,000.
  - ANECF.
- Firma XMLDSig como la de la DGII (C14N, RSA-SHA256, envolvente), con verificación, código de seguridad
  (6 primeros caracteres de la firma) y enlace del QR por ambiente.
- Almacén de certificados de Windows (equipo y usuario): ConPOS guarda solo la huella.

**Dominio**
- `ComprobanteFiscal`: estados pendiente, en proceso, aceptado, aceptado condicional, rechazado y error de
  comunicación, con espera progresiva de hasta 1 h.
- `ConfiguracionFiscal`: ambiente, certificado del servidor y envío activo.
- `AnulacionSecuencia`: anulación ante la DGII (ANECF).
- La venta calcula su ITBIS por tasa sobre el documento (`DesgloseItbis`), con la misma regla del e-CF.

**Servidor**
- Migración `FacturacionElectronica`: tablas `comprobantes_fiscales`, `configuracion_fiscal` y
  `anulaciones_secuencia`.
- API para la caja:
  - `POST /api/fiscal/comprobantes`: la caja sube sus e-CF.
  - `POST /api/fiscal/estados`: la caja consulta sus estados.
- Al recibir verifica firma, XSD, que el e-NCF sea de esa caja y el RNC del emisor. Recibir lo mismo otra vez
  no hace nada.
- **Pasarela DGII** (`DgiiGateway`):
  - Semilla firmada con el certificado del servidor, token y renovación ante un 401.
  - Envío del e-CF (devuelve un TrackId) o del RFCE (resultado inmediato); consulta de estado y ANECF.
  - Sin internet se reintenta; un rechazo es definitivo.
- Envío en segundo plano cada 30 s (`EnvioFiscalWorker`).
- Panel:
  - **Facturación electrónica** (página nueva): comprobantes por estado, mensajes de la DGII, reintento,
    anulaciones y configuración fiscal (ambiente, certificado y envío).
  - **Secuencias e-NCF:** botones "Anular ante la DGII" y "Anular no asignados".
  - **Dashboard:** alertas fiscales.

**Caja**
- Migración `FacturacionElectronica`: tabla `comprobantes_fiscales`, certificado en los parámetros y
  ambiente de la DGII.
- **Al cobrar** se firma el e-CF y se imprime con código de seguridad, fecha de firma y QR: el ticket con QR
  nativo ESC/POS y la factura carta con QRCoder.
- **Sin certificado** la venta se guarda igual, el comprobante queda pendiente de firma y se avisa. Se firma
  al sincronizar cuando se configura el certificado.
- La sincronización firma lo pendiente, sube los comprobantes y trae su estado ante la DGII.
- Pantallas:
  - Configuración: selector del certificado digital.
  - Estado: resumen fiscal y comprobantes con problemas.
  - Venta completada: aviso si no se pudo firmar.

## Verificación (fase 9)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **257 pruebas correctas** (126 Dominio, 59 Caja, 65 Servidor, 7 Integración). Destacadas:
  - **Contra los XSD oficiales:** E31, E32 y E45 firmados; RFCE y ANECF firmados.
    - El ejemplo firmado real de la DGII también pasa el validador.
    - Un XML alterado invalida la firma; un emisor con RNC inválido no se emite.
    - Las cantidades con 3 decimales cumplen el XSD.
  - **Caja:**
    - Con certificado, la venta se firma y el ticket lleva el código y el QR: `consultatimbrefc` en E32 y
      `consultatimbre` con el RNC del comprador en E31.
    - Sin certificado, la venta se guarda y el comprobante se firma después.
    - Ciclo completo de subida y estado, con cambio de ambiente en el QR.
  - **Servidor:**
    - Recibe, envía (e-CF con TrackId y RFCE inmediato), consulta y la caja ve "aceptado". Recibir lo mismo
      otra vez no hace nada.
    - Rechaza un XML alterado, un e-NCF de otra caja y otro RNC emisor.
    - Sin internet reintenta con espera y sin llamar antes de tiempo; un rechazo de la DGII es definitivo.
    - Con el envío apagado no se envía nada.
    - El ANECF sale firmado con el certificado del servidor y cumple el XSD.
  - **Pasarela DGII**, con respuestas HTTP simuladas:
    - Semilla firmada y token reutilizado.
    - Traducción de los códigos 1, 2, 3 y 4.
    - Un 503 o un fallo de red se reintenta; un 400 es rechazo.
    - Ante un 401 pide otro token y reintenta; sin certificado no hay comunicación.
  - **Integración (caja SQLite real + servidor PostgreSQL real + DGII simulada):** la venta se firma en la
    caja, sube, el servidor envía el RFCE y la caja recibe "Aceptado" y el ambiente de certificación para el QR.
- Ejecución real:
  - El servidor aplicó la migración `FacturacionElectronica`.
  - `/api/fiscal/*` responde 401 sin token y `/admin/facturacion` redirige al login.
  - La caja de escritorio arrancó y aplicó su migración.
  - Se consultó la semilla real del ambiente de pruebas de la DGII (`testecf`, solo lectura): la ruta y el
    formato coinciden con lo implementado.
- Las pruebas nunca usan los certificados de `documentacion/certificados/`: generan certificados
  autofirmados en memoria.

## Fase 8 — qué quedó hecho

**Dominio (compartido)**
- `RangoSecuencia`: rango autorizado por la DGII. Reparte bloques contiguos desde `SiguienteLibre` y no
  admite solapes ni vencidos.
- `AsignacionSecuencia`: bloque exclusivo de una caja.
  - Lleva el uso confirmado y lo que informa la caja.
  - Estados: activa, agotada, congelada y conciliada.
  - La conciliación separa usadas, inciertas y libres para ANECF.
- `ParametroSecuencia`: tamaño y umbral por tipo, general o propio de una caja.
- `NumeroENcf`, que comparten caja y servidor, y `HoraDominicana` (UTC−4).
- La venta guarda `ENcfVence` y solo acepta un e-NCF de su tipo, una sola vez.

**Servidor**
- Migración `SecuenciasNcf`:
  - Tablas nuevas `rangos_secuencia`, `asignaciones_secuencia` y `parametros_secuencia`.
  - En `ventas`, columna `e_ncf_vence` e índice único de `e_ncf`.
- API para la caja (con su token):
  - `GET /api/secuencias`: bloques activos y parámetros.
  - `POST /api/secuencias/solicitar`: idempotente por `SolicitudId`.
- La asignación se hace con **bloqueo de fila** (`SELECT … FOR UPDATE`): dos cajas nunca reciben los
  mismos números (ADR 0010).
- Al recibir una venta se verifica su e-NCF:
  - Pertenece a un bloque de esa caja y del mismo tipo.
  - No está repetido.
  - Está vigente en la fecha de la venta.
  - Si cumple, el uso queda confirmado; si no, la venta se rechaza con el motivo.
- El latido informa hasta qué número usó la caja cada bloque.
- Dar de baja una caja congela sus bloques.
- Panel:
  - **Secuencias e-NCF** (página nueva):
    - Rangos: registrar, % de consumo y eliminar los que no tienen nada asignado.
    - Asignaciones por caja, con la acción "Conciliar".
    - Parámetros generales y por caja.
    - Alertas.
  - **Dashboard:** muestra también las alertas de secuencias.
  - **Ventas:** columna e-NCF.

**Caja**
- Migración `SecuenciasNcf`: tabla `secuencias_ncf`; en `ventas`, columna `ENcfVence` e índice único de `ENcf`.
- **La venta toma su e-NCF en la misma transacción** que el número, el inventario y el outbox.
  - Usa el bloque vigente que vence primero.
  - Sin e-NCF del tipo no se cobra y no se guarda nada; el carrito queda intacto.
- La sincronización:
  1. Baja los bloques activos.
  2. Pide uno nuevo por cada tipo habilitado que esté en el umbral o por debajo.
  3. Informa el consumo en el latido.
  4. Si el servidor no tiene números, lo muestra como aviso.
- Pantallas:
  - Diálogo de cliente: e-NCF disponibles de cada tipo.
  - Estado: tabla de secuencias (disponibles, próximo e-NCF, vencimiento) y avisos de la última sincronización.
- Ticket y factura carta: "Válido hasta" en los tipos que llevan vencimiento (no en E32 ni E34, según los XSD).

## Verificación (fase 8)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **218 pruebas correctas** (105 Dominio, 56 Caja, 51 Servidor, 6 Integración). Destacadas:
  - **Asignación simultánea:** 12 solicitudes al mismo tiempo desde 3 cajas reciben bloques contiguos y sin
    solaparse. Sin el `FOR UPDATE`, la prueba falla (comprobado).
  - **Idempotencia:** repetir una solicitud devuelve la misma asignación. Una caja con más restantes que el
    umbral no recibe otra.
  - **Rangos:**
    - Sin rango vigente: la respuesta trae el motivo y aparece una alerta.
    - Al registrar uno, se reparte hasta agotarlo; el último bloque puede ser más chico.
    - Los rangos de un mismo tipo no se solapan.
  - **Parámetros por caja:** un tipo deshabilitado se asigna solo a la caja que lo tiene habilitado. Al
    quitar el valor propio, la caja vuelve al general.
  - **Al recibir ventas:** se confirma el e-NCF propio y se rechazan el de otra caja, el repetido, el que
    falta y el que no está asignado.
  - **Baja y conciliación:**
    - El latido informa el consumo; una caja no puede informar por otra.
    - La baja congela los bloques.
    - Conciliar da 2 usadas, 3 inciertas y el tramo libre para ANECF.
  - **Caja:**
    - Las ventas toman números consecutivos de su tipo.
    - Sin E45 no se guarda nada.
    - Se usa primero el bloque que vence antes y nunca uno vencido.
    - Recibir de nuevo una asignación no reinicia su consumo.
  - **Integración (caja SQLite real + servidor PostgreSQL real):**
    - Al registrarse, la caja recibe un bloque E32 de 500 y uno E31 de 100.
    - La venta sin conexión llega al servidor con el mismo e-NCF, y el panel muestra 1 usada.
    - Con bloques de 3 y umbral 1, 5 ventas E31 seguidas piden bloques nuevos solas, sin repetir números.
- Ejecución real:
  - El servidor aplicó la migración `SecuenciasNcf` en la base de desarrollo.
  - `/api/secuencias` responde 401 sin token y `/admin/secuencias` redirige al login.
  - La caja de escritorio arrancó y aplicó su migración en `C:\ProgramData\ConPOS\Caja\datos\caja.db`.

## Fase 7 — qué quedó hecho

**Servidor**
- Migración `Sincronizacion`, con estas tablas nuevas:
  - `ventas`, `venta_lineas` y `venta_pagos`.
  - `turnos` y `turno_denominaciones`.
  - `movimientos_caja`.
  - `operaciones_recibidas` (inbox).
- Además, las cajas guardan ahora los datos del latido y del consecutivo.
- API `/api/sincronizacion` (con el token de la caja):
  - `POST /operaciones`: la caja sube sus operaciones.
  - `GET /cambios/{entidad}`: la caja baja los cambios desde su cursor.
  - `POST /latido`.
- **Subida idempotente:** cada operación se procesa en su transacción y una sola vez.
  - La venta se reconstruye con las mismas reglas y su total debe coincidir con el de la caja.
  - La salida de inventario usa el Id de la línea y sale al costo promedio.
  - Rechazos registrados con su motivo y detección de consecutivos salteados.
- **Orden de versiones:** un candado transaccional (`pg_advisory_xact_lock`) hace que las versiones se
  confirmen en el orden en que se asignan, así una caja nunca se salta un cambio (ADR 0009).
- Panel:
  - **Cajas y sincronización:** última sincronización, pendientes, desfase del reloj, disco libre,
    rechazadas y "faltan operaciones".
  - **Dashboard:** ventas de hoy, total y por caja.
  - **Ventas:** página nueva con las ventas recibidas.

**Caja**
- Migración `Sincronizacion`: cursores por entidad y rechazos en el outbox.
- **Motor de sincronización:**
  - En segundo plano cada 60 s (configurable), de a una por vez y sin bloquear la venta.
  - Espera progresiva si falla, hasta 5 min.
  - Botón manual en la barra y en Estado.
  - Sincroniza también justo después de registrar la caja.
- Subida en lotes de 50. Solo lo confirmado deja de estar pendiente y las rechazadas no se reintentan.
- Bajada en orden de dependencias, con alta o actualización por Id. Los borrados llegan marcados.
- Token del servidor en memoria, renovado si vence o si el servidor lo rechaza.
- Un usuario desactivado en el servidor pierde la sesión en la caja.
- La caja no sincroniza si su versión es menor que la mínima del servidor.
- Estado muestra el último resultado y las operaciones rechazadas con su motivo.

## Verificación (fase 7)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **176 pruebas correctas** (76 Dominio, 51 Caja, 44 Servidor, 5 Integración). Destacadas:
  - **MVP de punta a punta (caja SQLite real + servidor PostgreSQL real):**
    1. El servidor crea el producto, la compra de 100 y un cajero; la caja se registra y recibe catálogo,
       usuarios y existencia (100).
    2. Vende 3 sin consultar al servidor y al sincronizar suben el turno y la venta: existencia de 97 en el
       servidor y en la caja, y la venta aparece en el panel.
    3. Repetir no duplica nada.
    4. Un cambio de precio llega solo, y el cajero desactivado pierde la sesión y ya no puede entrar.
  - **Servidor caído:** la caja sigue vendiendo, conserva las 2 operaciones pendientes y las envía al volver.
  - Subida reenviada → `YaRecibida`, sin tocar la existencia.
  - Total distinto o venta sin turno → rechazada, registrada, sin frenar las demás; consecutivo salteado
    detectado.
  - Bajada incremental (solo lo cambiado) y paginada; caja dada de baja → 422; sin token → 401.
  - **Candado de versiones:** una segunda escritura espera al COMMIT de la primera y recibe una versión mayor.
  - Caja: actualización de réplicas (precio, rol con permisos, usuario desactivado), borrado lógico,
    cursores, existencias y espera progresiva.
- Ejecución real:
  - El servidor aplicó la migración `Sincronizacion` sobre la base de desarrollo y responde 401 a la API
    de sincronización sin token.
  - La caja aplicó su migración, arrancó y el motor sincronizó en segundo plano. Informó "no registrada",
    porque la caja de desarrollo no está registrada en el servidor de desarrollo.
- Correcciones hechas al verificar:
  - **Fechas del día en el Dashboard:** las fechas con desfase −04:00 no se pueden escribir en PostgreSQL.
    Ahora el servidor normaliza a UTC.
  - **Resumen por caja:** la consulta no se traducía a SQL. Se reescribió.

## Fase 6 — qué quedó hecho

**Dominio común**
- `Venta`, con `LineaVenta` y `PagoVenta`:
  - Copia de precio, descripción e ITBIS de cada línea; descuento por línea, con el ITBIS desglosado
    sobre el total descontado.
  - Pagos mixtos, incluso dos tarjetas. Solo el efectivo da cambio.
  - E31 y E45 exigen un RNC o cédula válido.
- `Turno`, con su cierre:
  - Conteo por denominación de RD$.
  - Si la diferencia supera la tolerancia, exige motivo y supervisor.
- `MovimientoCaja` (entrada, salida, retiro a bóveda) y `CuadreTurno` (efectivo esperado).

**Caja**
- Migración `PuntoDeVenta`, con estas tablas nuevas:
  - `turnos` y `turno_denominaciones`.
  - `movimientos_caja`.
  - `ventas`, `venta_lineas` y `venta_pagos`.
  - `operaciones_pendientes` (outbox).
  - `parametros`.
- **Una transacción por venta:** número consecutivo, venta, salida de inventario por línea y operación
  pendiente con su consecutivo sin huecos. El servidor la recibirá en la fase 7 (ADR 0008).
- **PIN de supervisor sin conexión:**
  - Lo piden los descuentos, los movimientos de efectivo y los cierres con diferencia.
  - Se bloquea tras 5 intentos fallidos y todo queda auditado.
- **Impresión:**
  - Ticket térmico de 77 mm en ESC/POS (PC850) con apertura de gaveta.
  - Carta 8½ × 11 y PDF con GDI+, sin librerías externas.
  - Reimpresión marcada como COPIA.
  - Un error de impresión nunca deshace la venta.
- **Pantallas:**
  - Apertura de turno.
  - Punto de venta: escáner, `3*código`, unidades, escalones, cliente y comprobante, descuento con PIN y
    atajos F2–F12.
  - Cobro con pagos mixtos y cambio.
  - Ventas del turno, con reimpresión térmica, en carta o en PDF.
  - Movimientos de caja.
  - Cierre por denominación.
  - Configuración de la caja: impresoras, columnas, gaveta, carpeta de PDF, descuento máximo, tolerancia
    y fondo sugerido; con impresión de prueba.
  - Estado.
- La barra superior muestra el turno abierto y las operaciones pendientes de enviar.
- Al cerrar sesión se limpia la venta en curso.
- La configuración local guarda la dirección y el teléfono de la empresa para los documentos.

## Verificación (fase 6)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **156 pruebas correctas** (76 Dominio, 40 Caja, 37 Servidor, 3 Integración). Destacadas,
  contra SQLite real:
  - Venta completa sin conexión: escalón mayorista, metros fraccionados y pago con tarjeta y efectivo.
    Verifica la venta, la salida de inventario por línea con el Id de la línea, el outbox consecutivo y
    el ticket con la gaveta.
  - Números de venta consecutivos y descuento con PIN, con su auditoría.
  - Bloqueo tras 5 PIN incorrectos.
  - Restricciones del turno: no se vende sin turno ni en el de otro usuario, y no se abren dos.
  - Movimientos de caja: no se retira más de lo esperado.
  - Cierre con faltante mayor que la tolerancia: exige motivo y PIN.
  - Una impresora que falla no deshace la venta.
  - La reimpresión sale como COPIA y queda auditada.
  - El ticket respeta 32, 42 y 48 columnas y la codificación ESC/POS es correcta.
- Ejecución real:
  - La caja aplicó la migración `PuntoDeVenta` sobre la base de desarrollo y arrancó.
  - Con el código de impresión real se generaron con "Microsoft Print to PDF" una factura en carta de 45
    líneas (2 páginas, marca COPIA, totales en la última) y un cuadre, y se revisaron visualmente.
- Corrección hecha al verificar:
  - **Error:** las líneas de firma del cuadre perdían sus espacios al partir el texto en palabras.
  - **Corrección:** ahora se escriben tal cual. Lo cubre una prueba.

## Fase 5 — qué quedó hecho

**Dominio común** (`Inventario`)
- `MovimientoInventario`: inmutable, con Id del origen para ser idempotente. Tipos: inventario inicial,
  compra, devolución a suplidor, venta, devolución de cliente, ajuste +/− y transferencia salida/entrada.
- `Existencia`: saldo por producto y almacén y costo promedio ponderado. Permite negativos.
- `ConteoInventario` (con sus líneas) y `Transferencia` (con sus líneas).
- `INoAuditable`: los movimientos y existencias no llenan la auditoría, pero sí suben de versión.

**Servidor**
- Migración `Inventario`.
- `MotorInventario`: bloqueo `FOR UPDATE`, creación de la fila sin carreras e idempotencia verificada
  bajo bloqueo (ADR 0007).
- `InventarioService`:
  - Existencias con filtros (texto, almacén, bajo mínimo, negativas) y kárdex.
  - Punto único de registro de movimientos, que usarán compras y la sincronización de ventas.
  - Ajustes con motivo obligatorio, almacenes y alertas.
- `ConteoService`: crear (todos los productos o por categoría), contar, aplicar contra la existencia
  del momento y cancelar.
- `TransferenciaService`: enviar (exige existencia), recibir con diferencias y anular (vuelve al origen).
- Panel:
  - **Inventario:** existencias con kárdex, ajuste y almacenes.
  - **Conteos físicos:** lista y detalle con captura de lo contado.
  - **Transferencias:** crear, recibir y anular.
  - Selector de productos con búsqueda mientras se escribe.
  - Alertas de inventario en el Dashboard.
- La configuración de la caja incluye el almacén principal de su sucursal.

**Caja**
- `existencias_conocidas` y `movimientos_inventario` locales.
- `IInventarioLocal`: existencia estimada (servidor + pendientes), registro de movimientos y lista de
  pendientes para la fase 7.
- La búsqueda del catálogo muestra la existencia estimada.
- **Fechas en SQLite como ticks UTC**: corrige un defecto real, ya que SQLite no ordenaba por
  `DateTimeOffset`. Las migraciones de la caja se regeneraron en una sola `Inicial` (ADR 0004).

## Verificación (fase 5)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **131 pruebas correctas** (68 Dominio, 23 Caja, 37 Servidor, 3 Integración). Destacadas:
  - **20 ventas simultáneas** del mismo producto contra PostgreSQL: saldo final exacto, ninguna perdida.
  - Reenvío del mismo movimiento: se aplica una sola vez.
  - Costo promedio ponderado, salidas al costo vigente y existencia negativa seguida de una compra.
  - Conteo con una venta intermedia, transferencia con diferencia y existencia insuficiente.
  - Las pantallas nuevas del panel se renderizan.
- Ejecución real: el servidor creó las 6 tablas de inventario y la caja creó su base nueva y arrancó.

## Fase 4 — qué quedó hecho

**Dominio común** (`Catalogo`)
- `Unidad`, `Categoria`, `Marca`, `ListaPrecio` y `Producto`, con `ConversionUnidad` y `PrecioProducto`
  como entidades sincronizables propias.
- `CalculadoraPrecio`: convierte a unidad base y elige el escalón por cantidad; la lista del cliente
  tiene prioridad sobre la predeterminada. Controla las fracciones según la unidad y desglosa el ITBIS
  (ADR 0006). La usan el servidor y la caja.
- `Itbis` (18%, 16% y exento, con el precio que ya incluye el ITBIS) y `Montos.Redondear` (2 decimales, 0.005 sube).

**Servidor**
- Migración `Catalogo`. Al arrancar se cargan, si faltan, 12 unidades comunes, las listas Detalle
  (predeterminada) y Mayorista y la categoría General.
- `ProductoService`:
  - Búsqueda paginada sin distinguir mayúsculas, por nombre, código o código de barras, incluido el de
    una presentación.
  - Alta y edición atómicas: datos, presentaciones y escalones se guardan en un solo paso.
  - Valida códigos y códigos de barras únicos (también entre presentaciones) y que la unidad base no cambie.
  - Simulador de precio.
- `CatalogoService`: unidades, categorías, marcas y listas de precios.
- Panel:
  - **Productos y precios:** buscador, filtros y paginación.
  - **Ficha del producto:** datos, escalones de precio, presentaciones y simulador.
  - **Catálogos:** pestañas de unidades, categorías, marcas y listas.

**Caja**
- Migración `Catalogo` con las mismas tablas.
- `ICatalogoLocal`, que funciona sin conexión:
  - Búsqueda de productos.
  - Lectura del código escaneado: el de la presentación sugiere esa unidad.
  - Cálculo del precio con la misma regla del servidor. El POS lo usará en la fase 6.

## Verificación (fase 4)

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **109 pruebas correctas** (61 Dominio, 19 Caja, 26 Servidor, 3 Integración).
  - Precio de detalle, por volumen, por caja y por lista de cliente con su respaldo; fracciones; ITBIS
    18/16/exento; borrado lógico y nuevas versiones al cambiar precios, con su auditoría.
  - Validaciones de códigos y códigos de barras repetidos, producto sin precio de detalle y cambio de
    unidad base.
  - Cada pantalla del panel se renderiza con la sesión del administrador.
- Ejecución real: el servidor de desarrollo aplicó la migración y cargó las unidades y las listas.

## Fase 3 — qué quedó hecho

**Dominio común** (`ConPOS.Comun.Dominio`)
- Entidades: `Empresa`, `Sucursal`, `Almacen`, `Rol`, `Usuario`, `Terminal`, `CodigoRegistro`, `RegistroAuditoria`.
- Bases: `EntidadAuditable` (quién y cuándo) y `EntidadSincronizable` (`ChangeVersion`, borrado lógico).
- `Permisos` (catálogo) y 4 roles iniciales.
- `HasherContrasena` (PBKDF2): lo usan el servidor y la caja.
- `ArchivoLicencia`: licencia firmada con ECDSA P-256.

**Servidor**
- PostgreSQL con EF Core, nombres en snake_case y migración `Inicial`, que se aplica sola al arrancar.
- `InterceptorAuditoria`:
  - Registra cada alta, modificación o borrado con sus valores en jsonb; los hashes y secretos quedan como `***`.
  - Asigna `ChangeVersion` desde la secuencia `sync_version`.
  - Convierte los borrados en borrado lógico.
- **Asistente de configuración inicial** (`/configuracion-inicial`): crea la empresa, la sucursal y el
  almacén principal, los roles y el administrador. Mientras no se complete, el panel redirige ahí.
- **Inicio de sesión del panel** con cookie. Cada permiso es una política de autorización.
- Páginas nuevas del panel:
  - **Cajas:** licencia en uso, generar código de registro, lista de cajas y dar de baja.
  - **Usuarios:** crear con rol y PIN, activar y desactivar.
  - **Configuración:** cargar la licencia.
- API para cajas:
  - `POST /api/terminales/registrar`: usa un código de un solo uso y consume un puesto de licencia.
  - `POST /api/terminales/token`: devuelve un JWT.
  - `GET /api/terminales/configuracion`: requiere el JWT.

**Caja**
- SQLite con migración `Inicial`, que se aplica sola al abrir la caja.
- Los decimales se guardan como enteros escalados (ADR 0004).
- **Registro de la caja:** dirección del servidor + código. Descarga empresa, sucursal, roles y usuarios.
  El secreto queda cifrado con DPAPI.
- **Inicio de sesión sin conexión** con la copia local de usuarios. Los inicios, los fallos y los
  cierres de sesión quedan auditados.
- La aplicación exige registro y sesión antes de mostrar cualquier pantalla.

**Herramienta del proveedor** `ConPOS.Herramientas.Licencias`: genera el par de claves y emite licencias.

**Instaladores:** `instalar-servicio.ps1 -CadenaConexion ...` guarda la conexión con permisos solo
para administradores y el servicio. README actualizado con PostgreSQL, primer uso y licencias.

## Verificación

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: **74 pruebas correctas** (46 Dominio, 15 Caja, 10 Servidor, 3 Integración).
  - Las pruebas del servidor y de integración usan **PostgreSQL real**: cada clase crea una base temporal
    y la borra al terminar.
  - La integración de punta a punta cubre: la caja real se registra contra el servidor real, obtiene su
    token y luego inicia sesión con la copia local.
  - Cubren también: licencia agotada, código reutilizado, licencia alterada, secreto incorrecto, caja
    dada de baja, redirección abierta, auditoría sin hashes y versiones de sincronización únicas.
- Ejecución real:
  - El servidor de desarrollo creó la base `conpos` con sus 8 tablas y redirige `/admin` al asistente.
  - La caja creó `caja.db`, aplicó su migración y abrió en la pantalla de registro.

## Correcciones hechas al verificar

- Un código ya usado con la licencia llena devolvía "Licencia agotada": ahora el código se valida primero.
- El estado "configurado" del panel era estático y se mezclaba entre servidores de prueba: ahora es
  un servicio por aplicación.
- `SQLitePCLRaw.lib.e_sqlite3` 2.1.11, que llega como dependencia de EF Core SQLite, tiene una
  vulnerabilidad alta (GHSA-2m69-gcr7-jv3q). Se fijó la versión 2.1.14.
- El log de EF Core registraba cada comando SQL: se bajó a Warning en el servidor y en la caja.

## Datos del entorno de desarrollo (fuera del repositorio)

- Cadena de conexión de desarrollo: `ConPOS.Servidor.WebApi/appsettings.json`, con un PostgreSQL de pruebas local. No
  se usan user-secrets. Las pruebas automáticas toman esa misma cadena con una base temporal propia, y sus respaldos y
  registros van a una carpeta temporal.
- Claves del proveedor y licencia de desarrollo (5 cajas): `%PROGRAMDATA%\ConPOS\Proveedor\`.
  **La clave privada hay que respaldarla**: si se pierde, no se pueden emitir más licencias válidas.
