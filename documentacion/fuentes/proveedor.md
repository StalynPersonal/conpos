# ConPOS — Guía del proveedor

Esta guía es para **quien arma los instaladores y emite las licencias** de ConPOS (el proveedor / desarrollador). Explica cómo publicar una versión, armar el paquete de entrega, firmar los instaladores y generar las licencias.

> **Esta guía NO va en el paquete que recibe el cliente.** El cliente recibe el paquete `ConPOS-<versión>.zip`, su licencia `.conpos` y los tres manuales de usuario (instalación, caja y servidor). Lo de aquí es solo suyo.

---

## 1. Equipo del proveedor y requisitos

Todo lo de esta guía se hace en la PC de desarrollo, una vez por cada versión que se vaya a entregar.

- SDK de **.NET 10**.
- **Velopack CLI** (`vpk`): se instala una vez con `dotnet tool install -g vpk`. Sirve para crear el instalador de la caja y sus actualizaciones.

---

## 2. Tres cosas que no hay que confundir

| Acción | Para qué sirve | Cuándo se usa |
|---|---|---|
| **Compilar** | Convierte el código en programa, pero depende del .NET de su PC. Solo sirve para probar en desarrollo. | Durante el desarrollo. |
| **Publicar** | Arma el programa autocontenido (incluye el .NET), pero en archivos sueltos. | Lo llama el empaquetado. |
| **Empaquetar** | Publica servidor y caja, y arma los instaladores que hacen todo solos (PostgreSQL, base, servicio, firewall). | Para llevar a otra PC. |

Para instalar en otra PC se usa **empaquetar**: es publicar más armar el instalador, en un solo comando.

---

## 3. Armar los instaladores

### Paso 1 — Instalar Velopack (solo la primera vez)

Abra PowerShell y ejecute:

`dotnet tool install -g vpk`

Esto queda instalado para siempre en esa PC. No va en el servidor ni en las cajas.

### Paso 2 — Fijar la versión

El número de versión está en el archivo `Directory.Build.props`, en la etiqueta `<Version>`. Si va a sacar una versión nueva, súbala primero (por ejemplo `<Version>1.0.1</Version>`). **Velopack no vuelve a empaquetar una versión que ya existe**; si repite la misma, hay que usar la opción `-Reemplazar`.

### Paso 3 — Cerrar el servidor si está corriendo

Si tiene el servidor de ConPOS en ejecución en esa PC, ciérrelo antes de publicar: bloquea archivos y la publicación fallaría.

### Paso 4 — Generar el paquete de instalación

Desde la raíz del proyecto, ejecute:

`instaladores\empaquetar.ps1`

Toma la versión de `Directory.Build.props`. El script publica el servidor y la caja, arma el instalador de la caja con Velopack y lo deja todo junto.

**Resultado**, en `instaladores\salida\paquete\`:

- La carpeta `ConPOS-<versión>\` (todo listo, descomprimido).
- El archivo `ConPOS-<versión>.zip` (lo mismo, comprimido para copiar).

**Contenido del paquete:**

| Elemento | Para qué |
|---|---|
| `Instalar-Servidor.cmd` | Instala el servidor (pide permisos de administrador). |
| `Desinstalar-Servidor.cmd` | Detiene y elimina el servicio del servidor (pide permisos de administrador). |
| `LEEME.txt` | Resumen de los dos pasos de instalación. |
| `scripts\` | Scripts de instalación, desinstalación y restauración del servidor. |
| `servidor\` | Programa del servidor. Incluye el .NET. |
| `caja\ConPOS.Caja-win-Setup.exe` | Instalador de cada caja. |
| `caja\versiones\` | Paquetes de actualización de las cajas. |
| `documentacion\` | Los tres manuales de usuario: instalación, caja y servidor. |

### Paso 5 — Generar la herramienta de licencias (una sola vez)

La herramienta que emite las licencias se compila aparte, como un ejecutable que se abre con doble clic. Ejecute:

`instaladores\licencias\publicar.ps1`

**Resultado:** `instaladores\salida\licencias\ConPOS-Licencias.exe`.

Es un ejecutable autocontenido: corre en cualquier Windows sin instalar nada. **No forma parte del paquete que se entrega al cliente**: es solo para quien emite licencias (usted). Guárdelo en un lugar seguro. Se explica en la sección 4.

### Firma de código (opcional pero recomendado)

Sin firma de código, Windows SmartScreen muestra una advertencia al ejecutar los instaladores. Si el proveedor tiene un certificado de **firma de código**, puede firmarlos al empaquetar:

`instaladores\empaquetar.ps1 -ParametrosFirma "/a /fd sha256 /tr http://timestamp.digicert.com /td sha256 /f firma.pfx /p <clave>"`

La firma de código es distinta del certificado de la DGII de cada empresa; ese nunca se usa para firmar instaladores.

---

## 4. Licencias

La licencia es un archivo `.conpos` firmado que dice de qué empresa es (por su RNC) y cuántas cajas permite. El servidor solo acepta la licencia si el RNC coincide con el de la empresa configurada. Se valida sin internet.

### La clave del proveedor (lo más importante de todo)

Las licencias se firman con la **clave privada del proveedor**, que está en:

`C:\ProgramData\ConPOS\Proveedor\conpos-clave-privada.pem`

- Esa clave es la "llave maestra". Sin ella no se pueden emitir licencias nuevas.
- Su pareja, la **clave pública**, va dentro del servidor de ConPOS. Por eso los servidores ya instalados solo aceptan licencias firmadas con esa clave privada.
- **Haga dos respaldos de la clave privada** y guárdelos en lugares seguros (fuera del equipo). Nunca la comparta ni la entregue al cliente.

Si pierde la clave privada, no podrá emitir más licencias válidas para los servidores que ya tienen la clave pública configurada: tendría que generar un par de claves nuevo y reconfigurar cada servidor. Por eso el respaldo es crítico.

### Emitir una licencia con el asistente (doble clic)

En producción no se usa el código ni comandos. Haga **doble clic en `ConPOS-Licencias.exe`** (el que generó en el paso 5). Se abre un asistente que:

1. Busca sola la clave del proveedor en `C:\ProgramData\ConPOS\Proveedor`.
2. Le pregunta, uno por uno:
   - **Nombre del cliente** (razón social, de 2 a 150 caracteres).
   - **RNC o cédula** (el mismo que tendrá la empresa en ConPOS: 9 dígitos el RNC, 11 la cédula; puede llevar guiones).
   - **Cantidad de cajas** (de 1 a 999).
   - **Vence** (escriba una fecha como 31/12/2027, o pulse Enter para que **no venza**).
3. Muestra un **resumen** y pide confirmar (S/N).
4. Genera el archivo `.conpos`, lo comprueba y lo anota en el registro.
5. Pregunta si quiere generar otra licencia.

Las licencias generadas quedan en:

`C:\ProgramData\ConPOS\Proveedor\licencias\`

Y cada emisión se anota en el registro `C:\ProgramData\ConPOS\Proveedor\licencias-emitidas.csv` (fecha, cliente, RNC, cajas, vencimiento, identificador y ruta del archivo).

### Para otra empresa o más cajas

Para una empresa distinta, solo emita una licencia nueva con el nombre y el **RNC de esa empresa** y la cantidad de cajas que necesite. Una licencia sirve para una sola empresa (un solo RNC). Para probar dos cajas, ponga 2 o más.

### Qué pasa si cambia el desarrollador

El que quede a cargo solo necesita dos archivos, sin saber de código:

1. **`ConPOS-Licencias.exe`** (la herramienta).
2. **`conpos-clave-privada.pem`**, puesta en `C:\ProgramData\ConPOS\Proveedor\`.

Con eso: doble clic al `.exe`, responde las preguntas y emite la licencia. Por eso conviene entregarle también esta guía y los respaldos de la clave privada.

---

## 5. Entregar al cliente

### Qué copiar a la USB

- La carpeta **`ConPOS-<versión>\`** completa (o el `ConPOS-<versión>.zip`).
- El archivo de **licencia `.conpos`** del cliente.
- Si la PC destino **no tiene PostgreSQL**: el instalador `postgresql-xx-windows-x64.exe` (de postgresql.org, versión 16 o superior, Windows x64).

### Qué NO entregar al cliente

- Los **certificados de firma `.p12` / `.pfx`** de la empresa. Se instalan directo en el almacén de Windows de cada PC, como no exportables. Nunca van en carpetas o USB compartidas.
- La **clave privada del proveedor** (`conpos-clave-privada.pem`) y el **`ConPOS-Licencias.exe`**. Esos son suyos.
- Esta **Guía del proveedor** y los scripts de desarrollo.
- El **diccionario de datos** (`DICCIONARIO_BASEDATOS.xlsx`) y el **manual de pruebas** (`MANUAL_PRUEBAS.txt`): son documentación interna del proveedor/desarrollador. Al cliente solo van los tres manuales de usuario (instalación, caja y servidor).

La instalación en el cliente está en el **Manual de instalación** (ese sí se entrega).

---

## 6. Referencia de scripts

Todos están en la carpeta `instaladores\` del proyecto (los de proveedor) o dentro del paquete (los de cliente).

| Script | Quién lo usa | Qué hace |
|---|---|---|
| `empaquetar.ps1` | Proveedor | Arma el paquete completo (`ConPOS-<versión>.zip`). |
| `servidor\publicar.ps1` | Proveedor | Publica solo el servidor (lo llama empaquetar). |
| `caja\publicar.ps1` | Proveedor | Publica la caja y arma el Setup.exe con Velopack. |
| `licencias\publicar.ps1` | Proveedor | Genera `ConPOS-Licencias.exe` para emitir licencias. |
| `Instalar-Servidor.cmd` | Cliente | Instala el servidor completo (pide permisos de administrador). |
| `Desinstalar-Servidor.cmd` | Cliente | Quita el servicio del servidor (llama a `desinstalar-servicio.ps1`; pide permisos de administrador). |
| `scripts\instalar-servidor.ps1` | Cliente | El trabajo real del anterior (lo llama el .cmd). |
| `scripts\instalar-servicio.ps1` | Cliente | Reinstala solo el servicio de Windows. |
| `scripts\restaurar-respaldo.ps1` | Cliente | Restaura la base desde un `.dump`. |
| `scripts\desinstalar-servicio.ps1` | Cliente | Quita el servicio (no borra datos). |

---

## 7. Probar con dos cajas

Recuerde: **cada caja necesita su propio Windows**. Para probar con dos cajas y un servidor hay dos caminos:

- **Dos PC reales** en la misma red local, cada una apuntando al servidor (`http://IP-del-servidor:5080`).
- **Dos máquinas virtuales** (por ejemplo VirtualBox), una por caja, más el servidor (en una tercera VM o en el equipo anfitrión).

En ambos casos: la licencia debe permitir 2 cajas o más, y cada caja se registra por separado (consume un puesto y genera su propio identificador). No clone una máquina virtual con la caja ya registrada: se repetiría el identificador.

---

## 8. Solución de problemas del empaquetado

| Síntoma | Qué revisar |
|---|---|
| La publicación del paquete falla por archivos bloqueados | Cierre el servidor de ConPOS antes de ejecutar `empaquetar.ps1`. |
| "Velopack CLI no está instalado" | Ejecute `dotnet tool install -g vpk` en la PC del proveedor. |
| "La versión ... ya está empaquetada" | Suba el número en `Directory.Build.props` o use `-Reemplazar`. |

---

## 9. Archivos del proveedor (no se entregan)

- **Clave del proveedor** (`C:\ProgramData\ConPOS\Proveedor\conpos-clave-privada.pem`) y herramienta `ConPOS-Licencias.exe`: solo del proveedor.
- El **registro de licencias emitidas** (`licencias-emitidas.csv`).
- El certificado de **firma de código** (si lo tiene), distinto del certificado de la DGII de cada empresa.
