# Instaladores de ConPOS (versión básica)

El instalador final con asistente gráfico llega en la fase 14. Por ahora hay scripts de PowerShell.

## Servidor

### 1. PostgreSQL
Instalar PostgreSQL (16 o superior) como servicio de Windows. Se recomienda crear un usuario propio
para ConPOS en lugar de usar `postgres`:

```sql
CREATE ROLE conpos LOGIN PASSWORD 'una-clave-segura' CREATEDB;
```

ConPOS crea la base de datos y sus tablas al arrancar (aplica las migraciones automáticamente).

### 2. Publicar e instalar el servicio
1. En el equipo de desarrollo: `instaladores\servidor\publicar.ps1`
   (deja todo en `instaladores\salida\servidor`; incluye .NET, no hace falta instalarlo en el servidor).
2. Copiar `instaladores\` al equipo servidor.
3. En el servidor, PowerShell **como administrador**:
   ```powershell
   instaladores\servidor\instalar-servicio.ps1 -CadenaConexion "Host=localhost;Port=5432;Database=conpos;Username=conpos;Password=una-clave-segura"
   ```
   - Instala en `C:\Program Files\ConPOS\Servidor` y crea el servicio `ConPOS.Servidor`, con inicio
     automático y reinicio si falla.
   - Guarda la cadena de conexión en `appsettings.json`. Solo los administradores y el servicio pueden leer ese archivo.
   - Abre el puerto 5080 en el firewall para redes privadas y de dominio.
   - En una actualización se conserva el `appsettings.json` existente y no hace falta repetir `-CadenaConexion`.

### 3. Primer uso
1. Abrir `http://<ip-del-servidor>:5080/admin`. La primera vez aparece la **configuración inicial**:
   empresa, RNC, sucursal principal y usuario administrador.
2. Iniciar sesión con el administrador.
3. En **Configuración** cargar el archivo de licencia (`.conpos`) entregado por el proveedor.
4. En **Cajas y sincronización** generar un código de registro para cada caja.

Archivos del servidor en `C:\ProgramData\ConPOS\Servidor\`:
- `logs\`: registros.
- `licencia.conpos`: licencia cargada.
- `clave-jwt.key`: clave que firma los tokens de las cajas. Se genera sola; no se comparte.

Para quitar el servicio: `desinstalar-servicio.ps1`. No borra archivos, base de datos ni logs.

## Caja

1. Instalar una vez la herramienta de Velopack: `dotnet tool install -g vpk`
2. `instaladores\caja\publicar.ps1 -Version 0.1.0`
   genera `instaladores\salida\caja\versiones\ConPOS.Caja-win-Setup.exe` y los paquetes de actualización.
3. Ejecutar el `Setup.exe` en cada caja.
4. Al abrir la caja por primera vez aparece **Registrar esta caja**. Ahí se escribe la dirección del
   servidor (por ejemplo `http://192.168.1.10:5080`) y el código de registro. Cada caja registrada ocupa
   un puesto de la licencia.
5. Después se inicia sesión con los usuarios creados en el servidor. El inicio de sesión funciona sin conexión.

Archivos de la caja en `C:\ProgramData\ConPOS\Caja\`:
- `datos\caja.db`: base SQLite local. El secreto de la caja va cifrado con DPAPI y solo sirve en esa PC.
- `logs\`: registros.

La caja necesita **WebView2 Runtime**: viene con Windows 11; en Windows 10 hay que instalarlo.

### Impresora y gaveta de la caja

1. Instale el driver de la impresora térmica (ESC/POS, 77-80 mm) en Windows. La gaveta se conecta a la
   impresora.
2. En la caja, entre con un supervisor o administrador → **Configuración**:
   - **Impresora térmica:** elíjala de la lista y escriba los caracteres por línea (42 es lo normal).
   - **Gaveta:** active "Abrir la gaveta al cobrar en efectivo".
   - **Formato predeterminado:** térmica, carta o PDF.
3. Pulse **Imprimir prueba**: la regla de números debe salir completa en una línea y las tildes, bien.
4. Para PDF hace falta la impresora "Microsoft Print to PDF" de Windows (viene instalada en Windows 10
   y 11). Los PDF se guardan en `Documentos\ConPOS\Documentos` o en la carpeta configurada.

### Publicar una actualización para las cajas

```powershell
instaladores\caja\publicar.ps1 -Version 0.2.0 -CarpetaActualizaciones "C:\Program Files\ConPOS\Servidor\actualizaciones"
```

El servidor publica esa carpeta en `http://<servidor>:5080/actualizaciones`. Cada caja instalada
detecta y aplica la versión nueva desde ahí, nunca durante una venta.

## Licencias (solo el proveedor)

La herramienta `ConPOS.Herramientas.Licencias` firma las licencias con la **clave privada del proveedor**.
Esa clave nunca va en el repositorio ni se entrega a los clientes.

```powershell
dotnet run --project ConPOS.Herramientas.Licencias -- emitir --cliente "Ferretería X" --rnc 101000000 --cajas 3 --clave <ruta>\conpos-clave-privada.pem --salida ferreteria-x.conpos
```

La clave pública correspondiente está en `ConPOS.Servidor.Infraestructura/Servicios/ClavesProveedor.cs`.
