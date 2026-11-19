# Estado del proyecto ConPOS

Última actualización: 19/11/2026

| Fase | Descripción | Estado |
|---|---|---|
| 1 | Análisis y arquitectura (`PLAN_CONPOS.txt`, maquetas) | Completa |
| 2 | Solución .NET 10, estructura, instalador básico, actualización base | **Completa** |
| 3 | PostgreSQL + SQLite, migraciones, auditoría, seguridad, licencia por caja | Pendiente |
| 4 – 14 | Ver `PLAN_CONPOS.txt`, sección 4 | Pendiente |

## Fase 2 — qué quedó hecho

**Solución** `ConPOS.slnx` con 15 proyectos (`global.json` fija el SDK 10.0.201):

- Compartidos: `ConPOS.Comun.Dominio`, `ConPOS.Comun.Contratos`, `ConPOS.Comun.Fiscal`.
- Servidor: `ConPOS.Servidor.Aplicacion`, `.Infraestructura`, `.Interfaz`, `.WebApi`.
- Caja: `ConPOS.Caja.Aplicacion`, `.Infraestructura`, `.Interfaz`, `.Escritorio`.
- Pruebas (carpeta `Pruebas/`): Dominio, Servidor, Caja, Integracion.

**Servidor**
- API con Minimal APIs, manejo global de errores en formato ProblemDetails, Serilog (consola y archivo en
  `C:\ProgramData\ConPOS\Servidor\logs`), OpenAPI y Scalar (solo en Desarrollo).
- Puede ejecutarse como servicio de Windows (`ConPOS.Servidor`), escuchando en el puerto 5080.
- `GET /api/sistema/estado`: devuelve la versión del servidor, la versión mínima de caja, la hora y el ambiente.
- Panel `/admin` con Blazor Server y MudBlazor: menú con todos los módulos y un dashboard con el estado.
  Los demás módulos muestran "en construcción".
- `/actualizaciones` publica la carpeta con las versiones de la caja (Velopack).

**Caja**
- Ejecutable WinForms con BlazorWebView y MudBlazor; la ventana se abre maximizada.
- Cada 30 s consulta al servidor y muestra si está en línea o sin conexión.
- Detecta el desfase de reloj respecto al servidor y avisa si la caja es más vieja que la versión mínima.
- Actualizador Velopack: descarga desde `/actualizaciones` del servidor. Está desactivado al ejecutar
  desde Visual Studio.
- Serilog en `C:\ProgramData\ConPOS\Caja\logs`.

**Común**
- `BaseEntity` con UUID v7, `IAuditable`, `ISincronizable`, `DominioException`, enum `TipoComprobanteFiscal`.
- `FormatoENcf`: formatea y valida e-NCF (E + tipo + 10 dígitos).

**Instaladores básicos** (`instaladores/`)
- Servidor: `publicar.ps1`, `instalar-servicio.ps1` (servicio con reinicio automático y regla de
  firewall) y `desinstalar-servicio.ps1`.
- Caja: `publicar.ps1`, que genera `Setup.exe` con Velopack si está instalado `vpk`.

## Verificación

- `dotnet build`: 0 advertencias, 0 errores.
- `dotnet test`: 31 pruebas correctas (17 Dominio, 8 Caja, 4 Servidor, 2 Integración).
- Ejecución real:
  - El servidor responde en `/api/sistema/estado` y `/admin`.
  - La caja abre su ventana y hace **una sola** consulta al servidor al iniciar (`IMonitorConexion`
    comparte el estado entre pantallas).
  - Sin servidor, la caja sigue abierta y muestra "Sin conexión".
- El servidor publicado (self-contained, win-x64) arranca sin tener .NET instalado.
- `instalar-servicio.ps1` probado como administrador:
  - Instala el servicio con inicio automático, reinicio si falla y regla de firewall.
  - La API responde en `localhost`, `127.0.0.1` y `[::1]`, y el panel en `/admin`.
  - Al reinstalar conserva `appsettings.json`.
  - `desinstalar-servicio.ps1` deja el equipo limpio.
- `Setup.exe` de la caja generado con Velopack: `instaladores\salida\caja\versiones\ConPOS.Caja-win-Setup.exe`.

## Correcciones hechas al verificar

- El servidor escuchaba solo en IPv4 (`0.0.0.0`). Como Windows resuelve `localhost` primero como `::1`,
  cada conexión desde la misma PC tardaba unos 2 s. Ahora escucha en IPv4 e IPv6 (`http://*:5080`).
- La caja consultaba dos veces al iniciar; se unificó con `IMonitorConexion`.
- El log de la caja registraba una traza completa cada 30 s cuando no había servidor; se bajó a Warning.

## Pendiente para fases posteriores

- El `Setup.exe` no está firmado: Windows SmartScreen mostrará una advertencia al instalar.
  Para venderlo hace falta un certificado de firma de código (fase 14).
- El servicio corre como LocalSystem. Se cambiará a una cuenta de servicio dedicada en la fase 15 (seguridad).
- La instalación de la caja con `Setup.exe` y la actualización automática completa (0.1.0 → 0.1.1) no
  se probaron en este equipo para no instalar la caja aquí. Se probarán en una PC de pruebas o en la fase 14.
