# ConPOS — Manual de instalación

Esta guía explica, paso a paso, cómo instalar ConPOS en el negocio: el **servidor** y las **cajas**. Está pensada para la persona que instala el sistema en el equipo del cliente. No hace falta saber programar: todo se hace con asistentes ya preparados.

El sistema tiene dos programas:

- **Servidor:** guarda la base de datos, tiene el panel de administración (`/admin`) y envía los comprobantes electrónicos a la DGII. Es uno por negocio.
- **Caja:** el punto de venta. Puede haber una o varias. Vende aunque no haya conexión y se sincroniza con el servidor por la red local.

---

## 1. Antes de empezar

### Qué le entregó el proveedor

- El paquete **`ConPOS-<versión>.zip`** (o la carpeta `ConPOS-<versión>\` ya descomprimida).
- El archivo de **licencia `.conpos`** del negocio (dice el RNC de la empresa y cuántas cajas permite).

### Qué aporta la empresa

- El **certificado digital de firma** emitido para su RNC (archivo `.p12` o `.pfx` y su clave).
- Los **rangos de e-NCF** autorizados por la DGII (tipo, desde, hasta, vencimiento).

### Qué necesita cada equipo

**Servidor** (puede ser la misma PC de una caja en negocios de una sola caja):

- Windows 10 u 11 de 64 bits, o Windows Server 2016 o superior.
- 8 GB de RAM o más, disco SSD y al menos 20 GB libres.
- IP fija en la red local (o reservada en el router).
- Internet para el envío a la DGII. Las cajas solo necesitan la red local.

**Cada caja:**

- Windows 10 u 11 de 64 bits, 4 GB de RAM o más.
- Impresora térmica ESC/POS de 80 mm con su driver instalado. La gaveta va conectada a la impresora.
- Lector de código de barras en modo teclado.

> El servidor **ya incluye el .NET**: no hay que instalar ningún programa adicional. El único requisito externo es PostgreSQL, que el propio instalador instala si falta.

### Qué trae el paquete

| Elemento | Para qué |
|---|---|
| `Instalar-Servidor.cmd` | Instala el servidor (pide permisos de administrador). |
| `Desinstalar-Servidor.cmd` | Detiene y elimina el servicio del servidor (pide permisos de administrador). No borra la base, los respaldos ni los registros. |
| `LEEME.txt` | Resumen de los dos pasos de instalación. |
| `scripts\` | Scripts de instalación, desinstalación y restauración del servidor. |
| `servidor\` | Programa del servidor. **Incluye el .NET**: no hay que instalar nada más. |
| `caja\ConPOS.Caja-win-Setup.exe` | Instalador de cada caja. |
| `caja\versiones\` | Paquetes de actualización de las cajas (el instalador del servidor los publica). |
| `documentacion\MANUAL_INSTALACION.docx` | Este manual. |
| `documentacion\MANUAL_CAJA.docx` | Manual de uso de la caja (para el cajero). |
| `documentacion\MANUAL_SERVIDOR.docx` | Manual de uso del panel (para el administrador). |

---

## 2. Llevar los instaladores a la PC del cliente

Si copia por memoria USB:

- Copie la carpeta **`ConPOS-<versión>\`** completa (o el `ConPOS-<versión>.zip`).
- Copie el archivo de **licencia `.conpos`** del cliente.
- Si la PC del servidor **no tiene PostgreSQL**, lleve también su instalador `postgresql-xx-windows-x64.exe` (descárguelo de postgresql.org, versión 16 o superior, Windows x64).

**No** ponga en una USB compartida los **certificados de firma `.p12` / `.pfx`** de la empresa: se instalan directo en el almacén de Windows de cada PC, como no exportables.

---

## 3. Instalar el servidor

1. Copie la carpeta del paquete al disco, por ejemplo a `C:\Instaladores\ConPOS-1.0.0`. (No lo ejecute desde la USB.)
2. **PostgreSQL:**
   - Si ya está instalado (16 o superior), siga al paso 3. Necesitará la clave del usuario `postgres`.
   - Si no está, **arrastre el instalador de PostgreSQL (`postgresql-xx-windows-x64.exe`) sobre `Instalar-Servidor.cmd`**. ConPOS lo instala solo y le pide una clave para `postgres`. **Anótela en un lugar seguro.**
3. Haga doble clic en `Instalar-Servidor.cmd` y acepte el aviso de permisos de administrador.
4. Si Windows SmartScreen avisa, pulse **Más información → Ejecutar de todos modos** (pasa cuando el instalador no tiene firma de código; es seguro).

### Qué hace el instalador del servidor

De forma automática:

- **Revisa el equipo:** que sea Windows de 64 bits, versión 10 o superior; avisa si hay menos de 8 GB de RAM o menos de 5 GB libres.
- **Prepara PostgreSQL:** lo instala si hace falta, arranca el servicio y lo pone en arranque automático.
- **Crea la base `conpos` y su usuario** con una clave aleatoria (solo la primera vez). ConPOS crea sus tablas al arrancar.
- **Instala el servicio de Windows `ConPOS.Servidor`:** arranca con el equipo y, si falla, Windows lo reinicia al minuto.
- **Abre el puerto 5080** en el firewall, solo para redes privadas y de dominio.
- **Publica la versión de la caja** para las actualizaciones automáticas.
- **Verifica** que el servidor responda y abre el panel en el navegador. Al final muestra las direcciones para entrar desde otras PC.

### Actualizar el servidor a una versión nueva

Cuando el proveedor le entregue un paquete nuevo, ejecute su `Instalar-Servidor.cmd`. Se conservan la base, la clave y la configuración; la base se actualiza sola al arrancar, y la versión nueva de la caja queda disponible para todas.

---

## 4. Primer uso del panel

Abra `http://<IP-del-servidor>:5080/admin` desde el servidor o desde cualquier PC de la red.

1. **Configuración inicial:** empresa, RNC, sucursal principal y usuario administrador.
2. **Configuración → Licencia:** cargue el archivo `.conpos`. Debe ser del RNC de la empresa del paso 1; si no, no se carga.
3. **Certificado de firma del servidor:**
   - Haga doble clic en el `.p12` / `.pfx`, elija **Equipo local**, escriba la clave y deje la clave privada **no exportable**.
   - En **Facturación electrónica → Configuración fiscal**, elija el certificado y el ambiente de la DGII (pruebas, certificación o producción). Active el envío cuando corresponda.
4. **Secuencias e-NCF:** registre los rangos autorizados por la DGII (tipo, desde, hasta, vencimiento). Revise el tamaño de los bloques por caja.
5. **Usuarios y permisos:** cree los cajeros y supervisores. Los supervisores necesitan un PIN.
6. **Respaldos:** indique una **segunda carpeta en otro disco, en la red o en una memoria USB** y la hora del respaldo diario. Pulse **Respaldar ahora** para comprobarlo.
7. **Productos, inventario inicial, clientes y suplidores:** cárguelos antes de abrir las cajas.

> El manejo del panel, módulo por módulo, está en el **Manual del servidor**.

---

## 5. Instalar cada caja

1. Ejecute `caja\ConPOS.Caja-win-Setup.exe` con el usuario de Windows que usará la caja.
   - En Windows 10 instala también WebView2 Runtime si falta. En Windows 11 ya viene.
   - Se instala para ese usuario de Windows. Los datos van en `C:\ProgramData\ConPOS\Caja`.
2. En el panel: **Cajas y sincronización → Generar código** (vale 24 horas y una sola vez).
3. En la caja, pantalla **Registrar esta caja**: escriba la dirección del servidor, por ejemplo `http://192.168.1.10:5080`, y el código. Cada caja ocupa un puesto de la licencia.
4. Inicie sesión con un supervisor y vaya a **Configuración**:
   - **Impresora térmica:** elíjala, ponga 42 caracteres por línea y pulse **Imprimir prueba**. La regla debe salir completa y con tildes.
   - **Gaveta:** active "Abrir al cobrar en efectivo" y pruébela.
   - **Certificado de la caja:** instálelo en esa PC igual que en el servidor (Equipo local, no exportable) y elíjalo. Cada caja firma sus propios e-CF.
5. Pulse el botón de sincronizar (arriba a la derecha). La caja recibe productos, precios, usuarios, clientes y su **bloque de e-NCF**.
6. Haga una venta de prueba en ambiente de pruebas y verifique en el panel, en **Facturación electrónica**, que llegó.

La caja **vende sin conexión**. Lo pendiente se envía solo cuando vuelve el servidor; el contador "Pendientes" lo muestra.

### Importante: una caja por cada Windows

Cada caja guarda sus datos en la ruta fija `C:\ProgramData\ConPOS\Caja`, así que **no se pueden correr dos cajas en el mismo Windows**. Para dos cajas se necesitan dos equipos. El servidor, en cambio, puede ser uno solo y compartir equipo con una caja.

---

## 6. Actualizaciones de la aplicación

**Cajas (automático):**

- Cuando ven al servidor, una vez por hora como mucho, buscan una versión nueva.
- La descargan en segundo plano y la instalan **al cerrar ConPOS**. Al cerrar el turno se ofrece reiniciar para instalarla en ese momento.
- Nunca interrumpen una venta.

**Publicar una versión nueva:** ejecute `Instalar-Servidor.cmd` del paquete nuevo en el servidor. Actualiza el servidor y deja la versión nueva de la caja disponible para todas.

---

## 7. Respaldos y recuperación

### Respaldos automáticos

- **Servidor:** todos los días a la hora configurada, una copia de la base en `C:\ProgramData\ConPOS\Servidor\respaldos` y una copia en la segunda carpeta que indicó. Se conservan los días indicados. El panel muestra el último resultado y avisa si falló.
- **Cajas:** copia de su base al cerrar cada turno y una vez al día. Al sincronizar, la más nueva sube al servidor (panel → Respaldos). El servidor conserva todo.

### Restaurar el servidor (disco dañado, base corrupta)

1. Reinstale con `Instalar-Servidor.cmd` si hace falta.
2. En PowerShell como administrador: `scripts\restaurar-respaldo.ps1 -Archivo "<ruta>\conpos-AAAAMMDD-HHMMSS.dump"`. Pide escribir **SI** para confirmar; detiene el servicio, reemplaza la base y lo vuelve a arrancar.
3. Lo registrado después del respaldo se pierde en el servidor. Las cajas reenvían lo que aún tengan pendiente.

### Restaurar una caja (su base se dañó, en la misma PC)

1. Inicie sesión con un supervisor y vaya a **Configuración → Respaldos de esta caja**.
2. Pulse **Restaurar** en el respaldo más reciente (antes se guarda una copia de la base actual).
3. Cierre y vuelva a abrir ConPOS, y **sincronice antes de vender**. Hasta entonces la caja no emite comprobantes: así toma del servidor los últimos números usados y no repite ninguno.
4. Lo vendido después del respaldo que no llegó al servidor se pierde. Anótelo.

Un respaldo de caja solo se restaura en la misma PC: el secreto de la caja va cifrado para ese equipo.

### Caja perdida o PC nueva sin respaldo utilizable

1. En el panel, en **Cajas y sincronización**, dé de baja la caja. Se libera su puesto de licencia, su número queda disponible para reusar y su bloque de e-NCF queda congelado.
2. En **Secuencias e-NCF**, concilie el bloque. Luego, en **Facturación electrónica → Anulaciones**, envíe a la DGII el ANECF de los números libres.
3. Instale la caja de nuevo y regístrela **reusando su mismo número** en la sucursal (el selector lo ofrece marcado "reusar"). Así continúa la numeración de facturas, cobros, cotizaciones, devoluciones y turnos donde quedó la anterior (no vuelve a empezar en 1), y recibe un bloque de e-NCF nuevo.
4. Lo que la caja perdida no alcanzó a sincronizar se considera perdido.

---

## 8. Desinstalar

- **Servidor:** ejecute **`Desinstalar-Servidor.cmd`** y acepte el aviso de permisos de administrador (equivale a correr `scripts\desinstalar-servicio.ps1`). Detiene y elimina el servicio y la regla del firewall. **No** borra la base, los respaldos ni los registros.
- **Caja:** desde *Aplicaciones instaladas* de Windows. Los datos de `C:\ProgramData\ConPOS\Caja` (base, respaldos y registros) se conservan; la caché del navegador embebido (WebView2) sí se elimina. Antes, dé de baja la caja en el panel para liberar su puesto.

---

## 9. Solución de problemas

| Síntoma | Qué revisar |
|---|---|
| La caja dice "Sin conexión" | Que el servicio **ConPOS.Servidor** esté en ejecución (`services.msc`), la IP del servidor y el firewall (puerto 5080, red privada). |
| "Esta caja debe actualizarse" | Déjela conectada; se actualiza sola. Si se copió a mano (no con el Setup.exe), reinstálela. |
| "Licencia agotada" | Dé de baja las cajas que ya no se usan, o pida al proveedor una licencia con más cajas. |
| "La licencia es del RNC ... no corresponde a este negocio" | La licencia se emitió para otro RNC: pida al proveedor la del RNC de esta empresa. |
| "No hay e-NCF disponibles" | Registre en el panel un rango nuevo autorizado por la DGII y sincronice la caja. |
| "Esta caja se restauró desde un respaldo" | Sincronice con el servidor: después vuelve a emitir. |
| La caja no abre: "attempt to write a readonly database" | La base en `C:\ProgramData\ConPOS\Caja` la creó otro usuario de Windows. Como administrador, ejecute `instaladores\caja\reparar-permisos-caja.cmd` (o `icacls "%ProgramData%\ConPOS\Caja" /grant *S-1-5-32-545:(OI)(CI)M /T /C`). |
| El respaldo del servidor falla con "No se encontró pg_dump" | Instale las herramientas de línea de comandos de PostgreSQL. |
| El reloj de la caja va desfasado | La pantalla **Estado** de la caja lo muestra. Sincronice la hora de Windows con internet o con el servidor. |
| La impresión sale cortada o sin tildes | Caracteres por línea (42 para 80 mm) e impresora correcta en Configuración; driver ESC/POS del fabricante. |

**Registros:** servidor en `C:\ProgramData\ConPOS\Servidor\logs`; caja en `C:\ProgramData\ConPOS\Caja\logs`.

---

## 10. Rutas y puertos de referencia

| Para qué | Ruta o valor |
|---|---|
| Panel de administración | `http://<IP-del-servidor>:5080/admin` |
| Puerto del servidor (firewall) | `5080` (redes privadas y de dominio) |
| Puerto de PostgreSQL | `5432` |
| Programa del servidor | `C:\Program Files\ConPOS\Servidor` |
| Datos y respaldos del servidor | `C:\ProgramData\ConPOS\Servidor` |
| Datos y respaldos de cada caja | `C:\ProgramData\ConPOS\Caja` |
| Actualizaciones de cajas | `http://<servidor>:5080/actualizaciones` |

---

## 11. Archivos importantes de seguridad

- `C:\Program Files\ConPOS\Servidor\appsettings.json`: datos de conexión a la base. Solo lo leen los administradores y el servicio.
- **Certificados de firma (DGII):** siempre en el almacén de Windows con clave privada no exportable. Nunca copie los `.p12` / `.pfx` a carpetas compartidas.
- La **clave de `postgres`** y la licencia `.conpos`: guárdelas en un lugar seguro, fuera del servidor.
