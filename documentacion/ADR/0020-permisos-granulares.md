# ADR 0020 — Permisos granulares (Ver / Gestionar por módulo)

**Estado:** propuesta (pendiente de implementar)

## Contexto / problema

Hoy el panel usa **un permiso por módulo**, casi siempre con acceso total (ver + crear + editar), y
varios módulos van en bloque:

- `admin.productos` cubre **Productos, Catálogos y Promociones** a la vez (Catálogos y Promociones no
  tienen permiso propio).
- `admin.fiscal` cubre **Secuencias e-NCF y Facturación electrónica** juntas.
- `admin.usuarios` cubre **Usuarios y Roles/Permisos** juntos.
- `admin.inventario` cubre existencias, ajustes, transferencias, conteos y almacenes.
- `admin.compras` cubre órdenes de compra, recepciones y vencimientos.
- `admin.configuracion` cubre empresa, sucursales, parámetros de caja, correo SMTP y **licencia**.
- No existe el "solo ver": quien entra a un módulo puede editar.

Esto impide roles realistas como "ver productos sin cambiar precios", "registrar gastos sin tocar cobros"
o "ver reportes sin ver los márgenes".

## Decisión

Dividir los permisos del panel siguiendo tres reglas uniformes:

1. **Ver / Gestionar por módulo.** Cada módulo tiene un permiso **Ver** (solo lectura, entra a la pantalla)
   y un **Gestionar** (crear, editar, eliminar). **Gestionar implica Ver.**
2. **Acciones sensibles = permiso propio.** Lo irreversible o delicado no va dentro de "Gestionar":
   dar de baja una caja, ajustar inventario, reenviar/anular e-CF, cargar la licencia, restaurar respaldos.
3. **Separar lo que hoy va en bloque:** Productos ↔ Catálogos ↔ Promociones; Secuencias ↔ Facturación;
   Usuarios ↔ Roles/Permisos; Compras por sub-área; Configuración por sub-área.

El rol **Administrador sigue teniendo todos los permisos de forma dinámica** (`Permisos.Todos`, ya
re-sincronizado en cada arranque en `DatosBaseService`), así que **hereda automáticamente** cada permiso
nuevo sin que haya que editar su rol.

## Catálogo de permisos propuesto

Leyenda: **(opc)** = opcional, solo si se quiere el máximo detalle. Los códigos son tentativos.

### Caja (sin cambios)
Ya son por acción; se mantienen tal cual: `caja.vender`, `caja.cotizar`, `caja.credito`,
`caja.descuento`, `caja.devoluciones`, `caja.turno`, `caja.movimientos`, `caja.cierre-diferencia`,
`caja.abonos`, `caja.autorizar`, `caja.soporte`.
- **(opc)** `caja.reimprimir` — reimprimir un comprobante (marca COPIA).
- **(opc)** separar `caja.consultas` (ver reportes/consultas locales) de `caja.soporte` (configuración).

### Panel — Catálogo comercial

| Módulo | Permiso | Qué cubre |
|---|---|---|
| Productos | `productos.ver` | Ver productos y precios |
| | `productos.gestionar` | Crear y editar la ficha del producto |
| | `productos.precios` | Editar precios y listas de precio (toca márgenes) |
| Catálogos | `catalogos.ver` / `catalogos.gestionar` | Unidades, categorías, marcas, motivos de devolución, listas |
| Promociones | `promociones.ver` / `promociones.gestionar` | Ver / crear y editar promociones y kits |

### Panel — Inventario

| Permiso | Qué cubre |
|---|---|
| `inventario.ver` | Ver existencias |
| `inventario.ajustar` | Ajustes de inventario |
| `inventario.conteos` **(opc)** | Conteos físicos (si no, van dentro de `inventario.ajustar`) |
| `inventario.transferir` | Transferencias entre almacenes |
| `inventario.almacenes` | Crear y editar almacenes (**dueño único** del permiso; Configuración no lo duplica) |

### Panel — Compras

| Permiso | Qué cubre |
|---|---|
| `compras.ordenes.ver` / `compras.ordenes.gestionar` | Órdenes de compra: ver / crear, editar, cancelar |
| `compras.recepciones.ver` / `compras.recepciones.gestionar` | Recepciones: ver / recibir mercancía y registrar factura del suplidor |
| `compras.vencimientos.ver` | Pestaña Vencimientos (solo lectura) |

### Panel — Comercial y finanzas

| Módulo | Permiso | Qué cubre |
|---|---|---|
| Clientes | `clientes.ver` / `clientes.gestionar` | Ver / crear y editar clientes |
| | `clientes.credito` | Habilitar crédito y fijar el tope del cliente (riesgo financiero) |
| Suplidores | `suplidores.ver` / `suplidores.gestionar` | Ver / crear y editar suplidores |
| Finanzas — CxC | `finanzas.cxc.ver` / `finanzas.cxc.gestionar` | Cuentas por cobrar: ver / registrar cobros |
| Finanzas — CxP | `finanzas.cxp.ver` / `finanzas.cxp.gestionar` | Cuentas por pagar: ver / registrar pagos a suplidores |
| Finanzas — Gastos | `finanzas.gastos.ver` / `finanzas.gastos.gestionar` | Gastos: ver / registrar gastos |
| Despachos | `despachos.ver` / `despachos.entregar` | Ver conduces / registrar entregas y su comprobante firmado |

> Los tres `*.ver` de Finanzas podrían unirse en un solo `finanzas.ver` si se prefiere menos casillas.

### Panel — Fiscal

| Módulo | Permiso | Qué cubre |
|---|---|---|
| Secuencias e-NCF | `secuencias.ver` / `secuencias.gestionar` | Ver / registrar rangos, asignaciones, conciliación, ANECF |
| Facturación — Comprobantes | `fiscal.comprobantes.ver` | Ver estados de los e-CF ante la DGII |
| | `fiscal.comprobantes.reenviar` | Reenviar / reprocesar comprobantes rechazados |
| Facturación — Anulaciones | `fiscal.anulaciones` | Enviar anulaciones (ANECF) a la DGII |
| Facturación — Configuración | `fiscal.configuracion` | Certificado, ambiente DGII y envío automático |

### Panel — Operación y administración

| Módulo | Permiso | Qué cubre |
|---|---|---|
| Cajas y sincronización | `cajas.ver` | Ver cajas, estado y sincronización |
| | `cajas.registrar` | Generar código y registrar una caja |
| | `cajas.baja` | Dar de baja una caja (irreversible) |
| | `cajas.reprocesar` | Reprocesar operaciones rechazadas |
| Cuadres | `cuadres.ver` / `cuadres.cuadrar` | Ver / cuadrar los cierres de caja |
| Reportes | `reportes.ver` | Ver reportes |
| | `reportes.costos` | Ver costos y márgenes (si no, los reportes se muestran sin margen) |
| | `reportes.exportar` **(opc)** | Descargar Excel / PDF |
| Usuarios | `usuarios.ver` / `usuarios.gestionar` | Ver / crear y editar usuarios, resetear clave y PIN |
| Roles y permisos | `permisos.ver` / `permisos.gestionar` | Ver / crear y editar roles y sus permisos |

### Panel — Configuración (dividida)

| Permiso | Qué cubre |
|---|---|
| `configuracion.empresa` | Datos de la empresa y sucursales |
| `configuracion.parametros` | Parámetros y tolerancias de las cajas |
| `configuracion.correo` | Correo saliente (SMTP) |
| `configuracion.licencia` | Cargar / cambiar la licencia (muy sensible) |
| `respaldos.ver` / `respaldos.ejecutar` | Ver / respaldar y restaurar |
| `politicas.ver` / `politicas.gestionar` | Políticas fijas que se imprimen por tipo de documento |

### Pendiente futuro
- **Auditoría:** aún no hay pantalla. Cuando se agregue, su propio `auditoria.ver` (ver el rastro de
  auditoría es sensible).

Total aproximado: **~60 permisos** con los recomendados; los **(opc)** suman unos pocos más.

## "Gestionar implica Ver"

Cada código es una política de autorización (hoy se registra una por `Permisos.Todos` en
`DependencyInjection`). Para que marcar **Gestionar** active **Ver** sin tener que marcar las dos:

- Se define un mapa **`Implica`** en `Permisos` (p. ej. `productos.gestionar → productos.ver`,
  `cajas.baja → cajas.ver`, etc.).
- Al **guardar un rol**, se expanden los permisos: si tiene `X.gestionar` se añade `X.ver`.
- La política de `X.ver` se cumple si el usuario tiene `X.ver` **o** `X.gestionar` (lo resuelve un
  `AuthorizationHandler` que consulta el mapa).

## Impacto en la UI

- **Cada pantalla:** el `[Authorize]` pasa a exigir el `.ver` del módulo (para **entrar**). Dentro de la
  página, los botones **Nuevo / Editar / Eliminar** se muestran solo con el `.gestionar`, y cada acción
  sensible con su permiso propio (ej. el botón "Dar de baja" solo con `cajas.baja`, la pestaña
  "Configuración fiscal" solo con `fiscal.configuracion`).
- **Pantalla de Roles:** con ~60 permisos, la lista debe mostrarse **agrupada por módulo y plegable**,
  con el patrón *Ver arriba / acciones debajo*. Para el rol Administrador no se muestran casillas: se
  indica "tiene todo".
- **Menú lateral:** cada opción se muestra según el `.ver` correspondiente.

## Migración (sin romper los roles actuales)

Al desplegar, cada rol que tenga un permiso viejo recibe los nuevos equivalentes y sigue igual:

| Permiso viejo | Se convierte en |
|---|---|
| `admin.productos` | `productos.*` + `catalogos.*` + `promociones.*` |
| `admin.inventario` | `inventario.ver/ajustar/transferir/almacenes` (+ `conteos` si se usa) |
| `admin.compras` | `compras.ordenes.*` + `compras.recepciones.*` + `compras.vencimientos.ver` |
| `admin.clientes` | `clientes.ver/gestionar/credito` |
| `admin.finanzas` | `finanzas.cxc.*` + `finanzas.cxp.*` + `finanzas.gastos.*` |
| `admin.fiscal` | `secuencias.*` + `fiscal.comprobantes.*` + `fiscal.anulaciones` + `fiscal.configuracion` |
| `admin.cajas` | `cajas.ver/registrar/baja/reprocesar` |
| `admin.reportes` | `reportes.ver` (+ `costos`/`exportar` según se decida) |
| `admin.usuarios` | `usuarios.*` + `permisos.*` |
| `admin.configuracion` | `configuracion.empresa/parametros/correo/licencia` + `respaldos.*` |
| `admin.despachos` | `despachos.ver/entregar` |
| `admin.politicas` | `politicas.ver/gestionar` |

- El rol **Administrador** no necesita migración: toma `Permisos.Todos` en el arranque.
- **Ojo con la salvaguarda existente:** `UsuarioService` impide que el Administrador pierda
  "Usuarios y permisos" para que nadie quede sin poder editar roles. Esa comprobación debe pasar a
  referirse a `permisos.gestionar`.

## Alcance / archivos a tocar

- `ConPOS.Comun.Dominio/Seguridad/Permisos.cs` — nuevos códigos, descripciones, **grupo/módulo** y mapa
  `Implica`.
- `Rol.cs` / `DatosBaseService` — roles iniciales y la expansión "gestionar ⇒ ver" al guardar.
- Política de autorización (`DependencyInjection`) + un `AuthorizationHandler` para "implica".
- `UsuarioService` — actualizar la salvaguarda del Administrador (`AdminUsuarios` → `permisos.gestionar`).
- `[Authorize]` de ~20 páginas → el `.ver` del módulo; y mostrar/ocultar botones por `.gestionar`/acción.
- Pantalla de **Roles** agrupada y plegable.
- **Migración** de datos que reparte los permisos viejos (una vez, idempotente).
- Replicación a la caja: los roles ya se replican con su lista de permisos; no cambia el mecanismo.

Esfuerzo estimado: **mediano**. El grueso es repetitivo (ver/gestionar por pantalla), no complejo.
Conviene hacerlo por fases: primero el patrón y los splits pedidos (usuarios/roles, fiscal, inventario,
compras, promociones, catálogos), luego los de dinero/riesgo (precios, crédito, finanzas, costos,
configuración), y al final los opcionales.

## Plan de implementación por fases

Cada fase: compila, pruebas verdes, se actualiza `MANUAL_PRUEBAS.txt` y `ESTADO.md`. La migración de datos
deja los roles con **permisos viejos + nuevos** durante la transición, así que ninguna fase rompe lo anterior;
los códigos viejos se retiran solo en la última fase.

### Fase 1 — Base de permisos (dominio + autorización) ✅ HECHA
- `Permisos.cs`: agregar todos los códigos nuevos con **grupo/módulo**, descripciones y el mapa `Implica`
  (`X.gestionar ⇒ X.ver`, `cajas.baja ⇒ cajas.ver`, etc.). Se conservan los códigos viejos.
- Al **guardar un rol**, expandir los permisos con el mapa `Implica` (si tiene `X.gestionar`, se añade `X.ver`).
- Registrar las políticas de autorización de los códigos nuevos; `AuthorizationHandler` que resuelve "implica".
- `UsuarioService`: la salvaguarda del Administrador pasa a exigir `permisos.gestionar` (además de `AdminUsuarios`).
- **Migración idempotente** (en el arranque, `DatosBaseService`): cada rol con un permiso viejo recibe los nuevos
  equivalentes (tabla de migración de este ADR).
- Pruebas: mapa `Implica`, migración, roles iniciales.
- **DoD:** la UI no cambia todavía; la base queda lista. Entregable.

> **Hecho.** `Permisos.cs` tiene el catálogo nuevo (con grupo/módulo y descripción), el mapa `Implica`, la tabla
> `EquivalenciasLegado` y las funciones `Expandir`/`Migrar`. `Rol.AsignarPermisos` expande "gestionar ⇒ ver". La
> política de cada permiso (`DependencyInjection`) se cumple con el permiso exacto o cualquiera que lo implique.
> `DatosBaseService` migra los roles al arrancar (idempotente). `UsuarioService` exige `permisos.gestionar` en la
> salvaguarda del Administrador. Pruebas: dominio (`SeguridadTests`) y servidor (`MigracionPermisosTests`); suite
> completa verde (210 + 133 + 89).

### Fase 2 — Splits solicitados (los que originaron esto) ✅ HECHA (con un remanente a Fase 3)
Cambiar en cada pantalla el `[Authorize]` al `.ver` del módulo, mostrar botones/acciones por `.gestionar`/acción,
y el menú lateral por `.ver`:
- **Usuarios** y **Roles/Permisos** (dos permisos) — `Usuarios.razor`.
- **Facturación electrónica**: un permiso por pestaña (comprobantes.ver/reenviar, anulaciones, configuración) —
  `Facturacion.razor`; y **Secuencias e-NCF** aparte — `Secuencias.razor`.
- **Inventario**: ver / ajustar / transferir / almacenes (+ conteos opc) — `Inventario`, `Conteos`,
  `ConteoDetalle`, `Transferencias`.
- **Compras**: órdenes / recepciones / vencimientos — `Compras.razor`.
- **Promociones** y **Catálogos** con permiso propio (salen de `admin.productos`).
- Pruebas de autorización (`PanelTests`).
- **DoD:** cada módulo responde a su permiso fino.

> **Hecho.** El `[Authorize]` de las 23 páginas del panel pasa al `.ver` del módulo (la entrada queda **forzada en el
> servidor**); los endpoints HTTP del panel (descargas de PDF/Excel/zip, plantilla, comprobantes) usan su `.ver`/acción;
> el **menú lateral** muestra cada opción según su `.ver`. Los bloques se separaron con control por pestaña/acción:
> Usuarios ↔ Roles (`permisos.ver`), Facturación (comprobantes/`reenviar`, anulaciones, configuración), Compras
> (órdenes/recepciones/vencimientos), Inventario (ajustar/conteos/transferir/almacenes) y Cajas (registrar/baja/reprocesar).
> Para que ningún rol existente se quede fuera, la autorización acepta el permiso heredado equivalente (`Permisos.Satisfacen`).
>
> **Remanente (cerrado en Fase 3):** el ocultamiento por `.gestionar` de los botones Nuevo/Editar/Eliminar en las
> pantallas **CRUD de una sola superficie** (Catálogos, Clientes, Suplidores, Promociones, Secuencias, Despachos, Cuadres,
> Productos) se completó en la Fase 3 (ver más abajo). No hubo exposición en el intervalo: ningún rol es "solo ver" hasta
> que la **pantalla de Roles (Fase 3)** permite crearlos, y ese ocultamiento se añadió junto con ella.

### Fase 3 — Pantalla de Roles agrupada ✅ HECHA
- Rediseñar la UI de Roles: lista **agrupada por módulo y plegable** (usando `Permisos.Grupos`), patrón Ver/Gestionar;
  para el rol Administrador se muestra "tiene todo" (sin casillas). Hoy `RolesPanel` agrupa por prefijo `caja.`/`admin.`,
  así que **no muestra los códigos nuevos** (los conserva al editar, pero no se pueden marcar): esto se arregla aquí.
- **Cerrar el remanente de la Fase 2:** ocultar por `.gestionar` los botones Nuevo/Editar/Eliminar de las pantallas CRUD
  de una sola superficie (Catálogos, Clientes, Suplidores, Promociones, Secuencias, Despachos, Cuadres, Productos), y
  gatear dentro de `RolesPanel` la edición por `permisos.gestionar`. Debe quedar antes de permitir roles "solo ver".
- **DoD:** los roles se arman cómodamente con ~60 permisos y los botones responden a Ver/Gestionar.

> **Hecho.** `RolesPanel` se reescribió: toma los grupos de `Permisos.Catalogo` (excluyendo los códigos heredados),
> los muestra en **paneles plegables por `Grupo`** con casillas Ver/Gestionar; las implicadas (`Permisos.Implica`) salen
> **marcadas y deshabilitadas**, y el rol Administrador se presenta con un aviso "tiene todo" (sin casillas). Crear rol y
> los iconos Editar/Eliminar se gatean por `permisos.gestionar` (`AuthorizeView`). Se cerró el **remanente de la Fase 2**:
> las pantallas CRUD de una sola superficie (Catálogos, Clientes, Suplidores, Promociones, Secuencias, Despachos, Cuadres,
> Productos) resuelven su `.gestionar`/acción con `IAuthorizationService` en `OnInitializedAsync` y ocultan o deshabilitan
> los botones Nuevo/Editar/Eliminar, interruptores de estado y campos de captura cuando el usuario solo tiene `.ver`.

### Fase 4 — Dinero / riesgo ✅ HECHA
- `productos.precios`, `clientes.credito`, Finanzas por sub-área (CxC/CxP/Gastos), `reportes.costos`
  (+ `reportes.exportar` opc), Configuración dividida (empresa/parámetros/correo/**licencia**), `respaldos.*`,
  `politicas.*`.
- **DoD:** los permisos sensibles quedan separados y probados.

> **Hecho.**
> - **productos.precios:** la ficha de producto (`ProductoEditar`) muestra la tabla de precios **solo lectura** a quien
>   no lo tiene (los demás datos del producto los edita con `productos.gestionar`); en el listado (`Productos`) la
>   **importación desde Excel** —que trae precios— pide además `productos.precios`.
> - **clientes.credito:** el interruptor de crédito y el límite/plazo del cliente solo se editan con el permiso; sin él
>   la sección es informativa y se conserva lo que tenía al guardar.
> - **Finanzas por sub-área:** la página usa una **política de entrada compuesta** (`Permisos.Grupo.FinanzasVer`, se abre
>   con cualquiera de CxC/CxP/Gastos) y cada pestaña se muestra por su `.ver`; Registrar pago/notas por `finanzas.cxp.gestionar`
>   y Registrar/Clasificar gasto y Categorías por `finanzas.gastos.gestionar`.
> - **reportes.costos:** las columnas de **costo, ganancia y margen** (y el valor al costo del inventario) se **quitan en el
>   servidor** al generar y al exportar cuando el usuario no tiene el permiso (`SolicitudReporteDto.IncluirCostos`, autoritativo
>   desde el usuario, nunca desde la URL). `reportes.exportar` oculta además los botones Excel/PDF y 606/607.
> - **Configuración dividida:** otra política de entrada compuesta (`Permisos.Grupo.ConfiguracionVer`) y cada sección por su
>   permiso: datos de empresa y sucursales (`configuracion.empresa`), parámetros (`configuracion.parametros`), correo
>   (`configuracion.correo`) y licencia (`configuracion.licencia`).
> - **respaldos.ejecutar:** la configuración del respaldo automático y "Respaldar ahora" piden `respaldos.ejecutar`; ver y
>   descargar respaldos y el .zip de e-CF basta con `respaldos.ver`.
> - **politicas.gestionar:** las políticas de documento se editan con el permiso; sin él, solo lectura.
>
> Las dos políticas de entrada compuestas (`Permisos.Grupo`) no son permisos asignables: se registran aparte en la DI.
> Probado: stripper de columnas de costo (reportes) y validación de las políticas compuestas.

### Fase 5 — Caja (opcionales) y limpieza ✅ HECHA
- Caja: `caja.reimprimir` y separar consultas/soporte **descartados** (se decidió "solo limpieza y manual"):
  los permisos de la caja quedan como están.
- **Quitados los códigos viejos del catálogo y de la autorización**: los `admin.*` ya no están en
  `Catalogo`, `Todos` ni `Satisfacen` (se quitó el "folding" legado). Solo sobreviven como constantes y
  como claves de `EquivalenciasLegado`, que `Migrar` usa para la **limpieza de arranque**: convierte
  cualquier rol que todavía los tenga a los permisos granulares **y los quita** (porque `Ordenar` filtra
  por `Todos`, que ya no los contiene). `DatosBaseService` reasigna un rol cuando su conjunto migrado
  difiere del guardado (`SetEquals`), de modo que un rol con códigos viejos se limpia al arrancar sin
  perder acceso. Los presets de `Rol` (Supervisor, Almacén) ya usan los códigos granulares.
- Actualizado `fuentes/servidor.md` (sección Usuarios y permisos + menciones por módulo + Configuración)
  y **regenerado `MANUAL_SERVIDOR.docx`**; revisado `MANUAL_PRUEBAS.txt` (sección 3.1 Roles) al modelo
  granular (paneles plegables por módulo, Ver/Gestionar, total de 68, candado en "Gestionar roles y
  permisos").
- **DoD:** modelo nuevo limpio, sin rastros del viejo en catálogo/autorización, documentado. ✅

## Manuales

Al **implementar** esto hay que actualizar el **Manual del servidor** (fuente `documentacion/fuentes/servidor.md`,
sección "Usuarios y permisos"): describir los permisos agrupados por módulo y la regla Ver/Gestionar.
**No se toca ahora** porque el manual debe describir lo que el sistema hace hoy; se actualiza junto con el
código. El Manual de la caja no cambia (sus permisos siguen igual).
