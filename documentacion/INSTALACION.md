# ConPOS — Guía de instalación y mantenimiento

Para el técnico que instala ConPOS en una ferretería: un **servidor** (base de datos, panel de administración y envío a la
DGII) y una o más **cajas** que venden aunque no haya conexión.

---

## 1. Antes de empezar

**Servidor** (puede ser la misma PC de una caja en negocios de una sola caja):
- Windows 10/11 de 64 bits o Windows Server 2016 o superior.
- 8 GB de RAM o más, disco SSD y al menos 20 GB libres.
- IP fija en la red local (o reservada en el router).
- Internet para el envío a la DGII. Las cajas solo necesitan la red local.

**Cada caja:**
- Windows 10/11 de 64 bits, 4 GB de RAM o más.
- Impresora térmica ESC/POS de 77–80 mm con su driver instalado. La gaveta va conectada a la impresora.
- Lector de código de barras en modo teclado.

**Lo que entrega el proveedor:**
- El paquete `ConPOS-<versión>.zip`.
- El archivo de licencia `.conpos` con la cantidad de cajas.

**Lo que aporta la empresa:**
- El certificado digital de firma emitido para su RNC (archivo `.p12` o `.pfx` y su clave).
- Los rangos de e-NCF autorizados por la DGII.

**Contenido del paquete:**

| Archivo | Para qué |
|---|---|
| `Instalar-Servidor.cmd` | Instala el servidor (pide permisos de administrador). |
| `caja\ConPOS.Caja-win-Setup.exe` | Instalador de cada caja. |
| `caja\versiones\` | Paquetes de actualización de las cajas. El instalador del servidor los publica. |
| `scripts\` | Scripts de instalación, desinstalación y restauración del servidor. |
| `servidor\` | Programa del servidor. Incluye .NET: no hay que instalar nada más. |

---

## 2. Instalar el servidor

1. Copie la carpeta del paquete al servidor, por ejemplo a `C:\Instaladores\ConPOS-1.0.0`.
2. **PostgreSQL:**
   - Si ya está instalado (16 o superior), siga al paso 3. Necesitará la clave del usuario `postgres`.
   - Si no está, descargue el instalador de Windows x64 desde postgresql.org y **arrastre ese `.exe` sobre
     `Instalar-Servidor.cmd`**. El instalador de ConPOS lo instala en modo desatendido y le pide una clave para `postgres`.
     **Anótela en un lugar seguro.**
3. Haga doble clic en `Instalar-Servidor.cmd` y acepte el aviso de permisos de administrador. El instalador:
   - Revisa el equipo (Windows, memoria, disco).
   - Crea la base `conpos` y su usuario `conpos` con una clave aleatoria. Esa clave queda en `appsettings.json`, que solo
     pueden leer los administradores y el servicio.
   - Instala el servicio de Windows **ConPOS.Servidor**: arranca con el equipo y se reinicia solo si falla.
   - Abre el puerto **5080** en el firewall, solo para redes privadas y de dominio.
   - Publica la versión de la caja para las actualizaciones automáticas.
   - Verifica que el servidor responda y abre el panel en el navegador.
4. Si Windows SmartScreen avisa al ejecutar archivos del paquete, pulse **Más información → Ejecutar de todos modos**.
   Pasa cuando el instalador no tiene firma de código; ver la sección 9.

Para **actualizar** el servidor a una versión nueva, ejecute `Instalar-Servidor.cmd` del paquete nuevo. Se conservan la
base, la clave y la configuración, y la base se actualiza sola al arrancar.

---

## 3. Primer uso del panel

Abra `http://<IP-del-servidor>:5080/admin` desde el servidor o desde cualquier PC de la red.

1. **Configuración inicial:** empresa, RNC, sucursal principal y usuario administrador.
2. **Configuración → Licencia:** cargue el archivo `.conpos`. Debe ser del RNC de la empresa del paso 1: si no, no se
   carga.
3. **Certificado de firma del servidor:**
   1. Haga doble clic en el `.p12` / `.pfx`.
   2. Elija **Equipo local** y escriba la clave. Deje la clave privada **no exportable**.
   3. En **Facturación electrónica → Configuración fiscal**, elija el certificado y el ambiente de la DGII (pruebas,
      certificación o producción). Active el envío cuando corresponda.
4. **Secuencias e-NCF:** registre los rangos autorizados por la DGII (tipo, desde, hasta, vencimiento). Revise el tamaño de
   los bloques por caja.
5. **Usuarios y permisos:** cree los cajeros y supervisores. Los supervisores necesitan un PIN.
6. **Respaldos:** indique una **segunda carpeta en otro disco, en la red o en una memoria USB** y la hora del respaldo diario.
   Pulse **Respaldar ahora** para comprobarlo.
7. **Productos, inventario inicial, clientes y suplidores:** cárguelos antes de abrir las cajas.

---

## 4. Instalar cada caja

1. Ejecute `ConPOS.Caja-win-Setup.exe` con el usuario de Windows que usará la caja.
   - En Windows 10 instala también WebView2 Runtime si falta. En Windows 11 ya viene.
   - Se instala para ese usuario de Windows. Los datos van en `C:\ProgramData\ConPOS\Caja`.
2. En el panel: **Cajas y sincronización → Generar código** (vale 24 horas y una sola vez).
3. En la caja, pantalla **Registrar esta caja**:
   - Escriba la dirección del servidor, por ejemplo `http://192.168.1.10:5080`, y el código.
   - Cada caja ocupa un puesto de la licencia.
4. Inicie sesión con un supervisor y vaya a **Configuración**:
   - **Impresora térmica:** elíjala, ponga 42 caracteres por línea y pulse **Imprimir prueba**. La regla debe salir completa y
     con tildes.
   - **Gaveta:** active "Abrir al cobrar en efectivo" y pruébela.
   - **Certificado de la caja:** instale el certificado en esa PC igual que en el servidor (Equipo local, no exportable) y
     elíjalo. Cada caja firma sus e-CF.
5. Pulse el botón de sincronizar (arriba a la derecha). La caja recibe productos, precios, usuarios, clientes y su
   **bloque de e-NCF**.
6. Haga una venta de prueba en ambiente de pruebas y verifique en el panel, en **Facturación electrónica**, que llegó.

La caja **vende sin conexión**. Lo pendiente se envía solo cuando vuelve el servidor; el contador "Pendientes" lo muestra.

---

## 5. Actualizaciones

**Cajas** (automático):
- Cuando ven al servidor, una vez por hora como mucho, buscan una versión nueva en `http://<servidor>:5080/actualizaciones`.
- La descargan en segundo plano y la instalan **al cerrar ConPOS**. Al cerrar el turno se ofrece reiniciar para instalarla
  en ese momento.
- Nunca interrumpen una venta.

**Publicar una versión nueva:** ejecute `Instalar-Servidor.cmd` del paquete nuevo. Actualiza el servidor y deja la versión
nueva de la caja disponible para todas.

**Versión mínima:**
- En `C:\Program Files\ConPOS\Servidor\appsettings.json`, la clave `Sistema:VersionMinimaCaja` fija la versión más vieja que
  puede sincronizar.
- Una caja por debajo sigue vendiendo pero no sincroniza hasta actualizarse. Se actualiza sola al ver al servidor.

---

## 6. Respaldos y recuperación

**Respaldos automáticos:**
- **Servidor:** todos los días a la hora configurada, `pg_dump` de la base en `C:\ProgramData\ConPOS\Servidor\respaldos`
  (`conpos-AAAAMMDD-HHMMSS.dump`) y copia en la segunda carpeta. Se conservan los días indicados. El panel muestra el último
  resultado y avisa si falló.
- **Cajas:** copia de su base al cerrar cada turno y una vez al día, en `C:\ProgramData\ConPOS\Caja\respaldos` (las últimas
  14). Al sincronizar, la más nueva sube al servidor, que guarda las últimas 7 de cada caja (panel → Respaldos).
  - De paso se borra de la caja lo ya sincronizado que no hace falta: operaciones enviadas y movimientos confirmados de más
    de 30 días, y el XML de los e-CF aceptados de más de 90 días. El servidor conserva todo.

**Restaurar el servidor** (disco dañado, base corrupta):
1. Reinstale con `Instalar-Servidor.cmd` si hace falta.
2. En PowerShell como administrador:
   `scripts\restaurar-respaldo.ps1 -Archivo "<ruta>\conpos-AAAAMMDD-HHMMSS.dump"`
3. Lo registrado después del respaldo se pierde en el servidor. Las cajas reenvían lo que aún tengan pendiente.

**Restaurar una caja** (su base se dañó, en la **misma PC**):
1. Inicie sesión con un supervisor y vaya a **Configuración → Respaldos de esta caja**.
2. Pulse **Restaurar** en el respaldo más reciente. Antes se guarda una copia de la base actual.
3. Cierre y vuelva a abrir ConPOS, y **sincronice antes de vender**. Hasta entonces la caja no emite comprobantes: así toma
   del servidor los últimos e-NCF y consecutivos usados y **no repite ningún número**.
4. Lo vendido después del respaldo que no llegó al servidor se pierde. Anótelo.

**Caja perdida o PC nueva sin respaldo utilizable:**
1. En el panel, en **Cajas y sincronización**, dé de baja la caja. Se libera su puesto de licencia y su bloque de e-NCF
   queda congelado.
2. En **Secuencias e-NCF**, concilie el bloque. Luego, en **Facturación electrónica → Anulaciones**, envíe a la DGII el
   ANECF de los números libres.
3. Instale la caja de nuevo y regístrela con un código nuevo. Recibe otro bloque de números.

Un respaldo de caja solo se restaura en la misma PC: el secreto de la caja va cifrado para ese equipo.

---

## 7. Desinstalar

- **Servidor:** `scripts\desinstalar-servicio.ps1` como administrador. No borra la base, los respaldos ni los registros.
- **Caja:** desde *Aplicaciones instaladas* de Windows. Los datos de `C:\ProgramData\ConPOS\Caja` se conservan. Antes, dé de
  baja la caja en el panel para liberar su puesto.

---

## 8. Solución de problemas

| Síntoma | Qué revisar |
|---|---|
| La caja dice "Sin conexión" | Que el servicio **ConPOS.Servidor** esté en ejecución (`services.msc`), la IP del servidor, y el firewall (puerto 5080, red privada). |
| "Esta caja debe actualizarse" | La caja es más vieja que `VersionMinimaCaja`: déjela conectada; se actualiza sola. Si no está instalada con el `Setup.exe` (copia manual), reinstálela. |
| "Licencia agotada" | Dé de baja las cajas que ya no se usan, o pida al proveedor una licencia con más cajas. |
| "La licencia es del RNC ... no corresponde a este negocio" | La licencia se emitió para otro RNC: pida al proveedor la del RNC de esta empresa. |
| "No hay e-NCF disponibles" | Registre en el panel un rango nuevo autorizado por la DGII y sincronice la caja. |
| "Esta caja se restauró desde un respaldo" | Sincronice con el servidor: después vuelve a emitir. |
| El respaldo del servidor falla con "No se encontró pg_dump" | Instale las herramientas de línea de comandos de PostgreSQL o indique la ruta en `Respaldos:RutaPgDump` (appsettings.json). |
| El reloj de la caja va desfasado | La pantalla **Estado** de la caja lo muestra. Sincronice la hora de Windows con internet o con el servidor. |
| La impresión sale cortada o sin tildes | Caracteres por línea (42 para 80 mm) e impresora correcta en Configuración; driver ESC/POS del fabricante. |

**Registros:**
- Servidor: `C:\ProgramData\ConPOS\Servidor\logs`.
- Caja: `C:\ProgramData\ConPOS\Caja\logs`.

---

## 9. Seguridad y archivos importantes

- `C:\Program Files\ConPOS\Servidor\appsettings.json`: cadena de conexión a la base. Solo la leen los administradores y el
  servicio.
- `C:\ProgramData\ConPOS\Servidor\clave-jwt.key`: firma las credenciales de las cajas. Se genera sola, con permisos
  restringidos. No se comparte.
- **Certificados de firma:** siempre en el almacén de Windows con clave privada no exportable. Nunca copie los `.p12` / `.pfx`
  a carpetas compartidas.
- La **clave de `postgres`** y la licencia `.conpos`: guárdelas en un lugar seguro, fuera del servidor.
- **Firma de código del instalador:** si el proveedor tiene un certificado de firma de código, lo indica al empaquetar
  (`empaquetar.ps1 -ParametrosFirma "..."`). Así Windows no muestra la advertencia de SmartScreen.
