# Estado del proyecto ConPOS

Última actualización: 20/11/2026

| Fase | Descripción | Estado |
|---|---|---|
| 1 | Análisis y arquitectura (`PLAN_CONPOS.txt`, maquetas) | Completa |
| 2 | Solución .NET 10, estructura, instalador básico, actualización base | Completa |
| 3 | PostgreSQL + SQLite, migraciones, auditoría, seguridad, licencia por caja | **Completa** |
| 4 | Productos, unidades, conversiones y precios | Pendiente |
| 5 – 14 | Ver `PLAN_CONPOS.txt`, sección 4 | Pendiente |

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

- Cadena de conexión de desarrollo y de pruebas: **user-secrets** de `ConPOS.Servidor.WebApi`,
  `ConPOS.Pruebas.Servidor` y `ConPOS.Pruebas.Integracion`.
- Claves del proveedor y licencia de desarrollo (5 cajas): `C:\Users\scontreras\ConPOS-Proveedor\`.
  **La clave privada hay que respaldarla**: si se pierde, no se pueden emitir más licencias válidas.

## Pendiente para fases posteriores

- Sincronización de usuarios y roles después del registro (fase 7). Por ahora la caja solo tiene lo
  descargado al registrarse.
- Uso del PIN de supervisor en la caja (fases 6 y 10).
- Serializar los registros de caja simultáneos y usar una cuenta de servicio dedicada (fase 15, ADR 0005).
- `Setup.exe` sin firma de código (fase 14).
