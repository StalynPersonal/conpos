# ADR 0016 — Despliegue, respaldos y actualizaciones

**Estado:** aceptada (fase 14)

## Paquete de entrega
- `instaladores\empaquetar.ps1` genera `ConPOS-<versión>.zip` con:
  - `Instalar-Servidor.cmd`;
  - los scripts;
  - el servidor publicado (autocontenido, incluye .NET);
  - `ConPOS.Caja-win-Setup.exe`;
  - los paquetes de actualización de la caja;
  - la guía `documentacion\MANUAL_INSTALACION.docx`.
- La versión sale de `Directory.Build.props`: **1.0.0**.
- **Servidor sin instalador gráfico:** no hay Inno Setup ni WiX en el equipo de desarrollo, y un instalador gráfico no
  agrega nada a lo que hace el script.
  - `Instalar-Servidor.cmd` pide permisos de administrador y ejecuta `instalar-servidor.ps1`.
  - El script revisa el equipo (Windows 10/11 de 64 bits, RAM, disco) e instala PostgreSQL en modo desatendido si se le
    pasa su instalador.
  - Crea el usuario `conpos` con una clave aleatoria de 24 caracteres y la base. La clave solo queda en `appsettings.json`,
    con permisos para administradores y SYSTEM.
  - Instala el servicio (reinicio automático), abre el puerto en redes privadas y de dominio, y publica las actualizaciones
    de la caja.
  - Verifica `/api/sistema/estado` y abre el panel.
  - Si ya está instalado, actualiza y conserva la base y la configuración.
- **Caja:** Velopack (`Setup.exe`) con `--framework webview2`, que instala WebView2 en Windows 10 si falta.
  - Sigue instalándose por usuario de Windows, como diseña Velopack (ADR 0003). Los datos ya estaban en
    `C:\ProgramData\ConPOS\Caja` y no dependen del usuario.
- **Firma de código:** opcional con `-ParametrosFirma` (signtool vía `vpk --signParams`). Sin certificado del proveedor,
  SmartScreen advierte; la guía explica cómo continuar. El certificado de la DGII de la empresa nunca se usa para esto.
- Velopack no reempaqueta una versión existente (guarda el historial para los paquetes delta): se sube la versión, o
  `-Reemplazar`.

## Respaldos del servidor (flujo 3.23)
- **Configuración en la base** (`configuracion_respaldo`, editable en el panel → Respaldos): activo, hora, carpeta, segunda
  carpeta (otro disco, red o USB) y días que se conservan.
- **Ejecución:** `RespaldoWorker` revisa cada 5 minutos si toca (una vez al día después de la hora; si falló, reintenta a la
  hora).
  - Ejecuta `pg_dump --format=custom` con la conexión del servidor. La clave va por `PGPASSWORD`, nunca en la línea de
    comandos.
  - `pg_dump` se busca en `Respaldos:RutaPgDump`, luego en el PATH y luego en la instalación más nueva de
    `Archivos de programa\PostgreSQL`.
  - Escribe a un archivo `.parcial` y lo renombra al terminar: nunca queda un respaldo a medias con nombre válido.
  - Borra solo los `conpos-*.dump` vencidos.
- **Restauración:** `restaurar-respaldo.ps1` usa `pg_restore --clean --single-transaction`. Si falla, la base queda como
  estaba.

## Respaldos de la caja
- **Copia en caliente** con la API de respaldo de SQLite. Es consistente aunque la caja esté vendiendo.
- **Cuándo:** al cerrar el turno y una vez al día (antes de sincronizar, con o sin servidor). Se conservan 14 en
  `...\Caja\respaldos`.
- **Subida:** el más nuevo sin subir se sube al sincronizar. El servidor guarda los últimos 7 por caja.
  - El `HttpClient` de la caja ya no tiene límite global: cada llamada lleva el suyo, 5 s las normales y 10 min la subida.
- **Purga después de cada respaldo:**
  - operaciones enviadas y movimientos confirmados de más de 30 días;
  - el XML de los e-CF aceptados de más de 90 días (el servidor los conserva; la subida solo usa los "Firmados").
- **Restaurar:** desde Configuración, solo un respaldo de la misma caja (mismo TerminalId) y antes se copia la base actual.

### Restaurar sin repetir números (defectos encontrados por la prueba de punta a punta)
Una base restaurada está "atrasada" respecto de lo que ya llegó al servidor. Se encontraron dos problemas:
1. **e-NCF repetidos:** la secuencia local volvía atrás.
   - El servidor ahora manda a la caja también sus bloques **agotados**, y en cada bloque el último número que sabe usado
     (confirmado o informado en el latido).
   - La caja nunca queda por detrás de eso.
   - Además, una caja restaurada **no emite comprobantes hasta sincronizar** (`RestauradaEn`).
2. **Consecutivos repetidos:** la venta nueva salía con un número de venta que el servidor ya tenía. El índice único daba
   error 500 y la caja habría quedado trabada reintentando.
   - El servidor manda el último consecutivo recibido de la caja en ventas, abonos, cotizaciones y devoluciones.
   - La caja numera por encima.

Lo vendido después del respaldo que nunca llegó al servidor se pierde. Es el escenario E del plan y la guía lo indica.

## Actualizaciones automáticas (flujo 3.24)
- Cuando la caja ve al servidor revisa si hay versión nueva, como mucho una vez por hora. Lo hace también si está por debajo
  de la versión mínima: es la única forma de volver a sincronizar.
- La descarga en segundo plano y deja la instalación programada para **cuando se cierre la aplicación** (Velopack
  `WaitExitThenApplyUpdates`). Nunca interrumpe una venta.
- La barra muestra "Versión x lista". Al cerrar el turno se ofrece reiniciar para instalarla.

## Seguridad (pendientes del ADR 0005)
- **Registro de cajas serializado** con el candado global: dos registros simultáneos no pasan de la licencia ni usan el
  mismo código.
  - La prueba (5 registros a la vez con un puesto) pasa también sin el candado, porque el índice único del número de caja
    ya hace chocar a los demás. El candado lo garantiza sin depender de ese detalle.
- **`clave-jwt.key`:** al crearse queda sin herencia de permisos. Control total solo para Administradores, SYSTEM y la cuenta
  que la creó (el servicio).
- **El servicio sigue como LocalSystem:** necesita la clave privada del certificado de la DGII en el almacén del equipo,
  `pg_dump` y `ProgramData`. Una cuenta virtual exigiría dar permisos a la clave del certificado en cada instalación.

## Pendiente
- Si una operación de caja falla en el servidor con un error técnico (no de negocio), el lote completo se reintenta y la cola
  de esa caja se detiene hasta corregirlo. Queda en el log del servidor y la caja lo muestra como error de sincronización.
- Bloquear la emisión con el reloj de la caja muy desfasado (hoy solo se alerta).
- Probar `instalar-servidor.ps1` en un equipo limpio con permisos de administrador. Aquí se validó la sintaxis y se generó
  el paquete, pero no se instaló el servicio porque la sesión no era de administrador.
