# ConPOS

Punto de venta para ferreterías de República Dominicana: las cajas siguen vendiendo sin conexión, sincronizan con un
servidor central en la red local y emiten comprobantes fiscales electrónicos (e-CF) directamente con la DGII.

**Versión 1.0.0** · .NET 10 · PostgreSQL · SQLite · Blazor + MudBlazor

---

## Qué hace

- **Caja:** venta con fracciones (metros, libras, pies) y presentaciones.
  - Precios por lista y por volumen, promociones y kits.
  - Contado, tarjeta, transferencia, crédito o mixto.
  - Cotizaciones, devoluciones (nota de crédito E34), abonos, conduces de despacho, ventas suspendidas y movimientos
    de caja.
  - Apertura y cierre de turno con cuadre.
  - Impresión en térmica de 77 mm, en carta o en PDF, y envío de la factura por correo.
- **Sin conexión:** la caja trabaja con su propia base SQLite y una cola de operaciones (outbox). Al reconectarse
  sube lo pendiente sin duplicarlo y baja los cambios del catálogo por versión.
- **Facturación electrónica:**
  - Cada caja firma sus e-CF (E31, E32, E34) con el certificado del contribuyente.
  - El servidor los envía a la DGII, consulta su estado y emite los suyos: E33, E41 y E43.
  - Asignación de secuencias e-NCF por caja, ANECF y formatos 606/607.
- **Panel web de administración** (`/admin`):
  - Productos, inventario por almacén, conteos y transferencias.
  - Compras, cuentas por cobrar y por pagar, gastos y notas de suplidores.
  - Promociones, clientes, usuarios y permisos.
  - Secuencias, facturación electrónica y monitor de cajas.
  - Reportes con gráficos (Excel y PDF), respaldos e importación de productos desde Excel.
- **Licencia por caja:** un archivo firmado con la cantidad de cajas, que se valida sin internet.

## Arquitectura

```
          ┌──────────── Red local (HTTP) ────────────┐
 Caja 1 ──┤                                          │
 Caja 2 ──┤   Servidor ConPOS (servicio de Windows)  ├── HTTPS ── DGII
 Caja N ──┤   API /api + panel /admin + PostgreSQL   │
          └──────────────────────────────────────────┘
 Cada caja: WinForms + BlazorWebView + SQLite (vende sin servidor)
```

El servidor sigue Clean Architecture (Dominio → Aplicación → Infraestructura → WebApi) con Minimal APIs, sin CQRS. La
caja replica el mismo patrón sobre SQLite. El dominio, los contratos y la parte fiscal se comparten entre los dos.

| Proyecto | Qué contiene |
|---|---|
| `ConPOS.Comun.Dominio` | Entidades y reglas puras (precios, ITBIS, inventario, ventas, promociones, kits). |
| `ConPOS.Comun.Contratos` | JSON de la API entre la caja y el servidor. |
| `ConPOS.Comun.Fiscal` | e-CF: XML, validación XSD, firma XMLDSig, código de seguridad. |
| `ConPOS.Comun.Reportes` | Documentos de reporte, Excel y PDF sin librerías externas, formatos 606/607. |
| `ConPOS.Servidor.Aplicacion` | Servicios de aplicación del servidor. |
| `ConPOS.Servidor.Infraestructura` | EF Core con PostgreSQL, repositorios, migraciones, gateway de la DGII, respaldos. |
| `ConPOS.Servidor.Interfaz` | Panel de administración (Blazor Server + MudBlazor). |
| `ConPOS.Servidor.WebApi` | Host: Minimal APIs, autenticación, servicio de Windows, tareas de fondo. |
| `ConPOS.Caja.Aplicacion` | Servicios de la caja: venta en curso, turno, sincronización, impresión. |
| `ConPOS.Caja.Infraestructura` | EF Core con SQLite, cliente HTTP del servidor, firma con el almacén de Windows. |
| `ConPOS.Caja.Interfaz` | Pantallas de la caja (Razor + MudBlazor). |
| `ConPOS.Caja.Escritorio` | Aplicación WinForms que aloja la interfaz (BlazorWebView), la impresión y las actualizaciones (Velopack). |
| `ConPOS.Herramientas.Licencias` | Herramienta del proveedor (`ConPOS-Licencias.exe`): asistente que genera claves y licencias. |
| `Pruebas/*` | xUnit: dominio, caja, servidor e integración caja-servidor. |

## Requisitos para desarrollar

- Windows 10/11 de 64 bits. La caja usa WinForms y WebView2.
- [.NET SDK 10.0.201](https://dotnet.microsoft.com/) o superior de la misma versión (ver `global.json`).
- PostgreSQL 13 o superior (se usa la 18). Debe permitir la extensión `pg_trgm`, que viene con PostgreSQL.

## Puesta en marcha

1. **Cadena de conexión del servidor:** en `ConPOS.Servidor.WebApi/appsettings.json` (`ConnectionStrings:ConPOS`). La
   del repositorio es de un PostgreSQL de pruebas local. En el servidor del cliente, el instalador escribe la suya en
   el `appsettings.json` de la carpeta instalada, que nunca pasa por el repositorio. No se usan user-secrets: en
   desarrollo pisarían la cadena del `appsettings.json`.

2. **Servidor:** al arrancar aplica las migraciones y abre el panel en `http://localhost:5080/admin`. La primera vez
   pide los datos de la empresa y el usuario administrador.

   ```powershell
   dotnet run --project ConPOS.Servidor.WebApi
   ```

3. **Licencia:** se genera con la herramienta del proveedor. `instaladores/licencias/publicar.ps1` crea
   `ConPOS-Licencias.exe`, un asistente que se abre con doble clic:
   - pregunta el cliente, el RNC, las cajas y el vencimiento, y valida cada dato;
   - firma y comprueba la licencia;
   - la anota en `licencias-emitidas.csv`.

   Las claves y las licencias quedan en `%PROGRAMDATA%\ConPOS\Proveedor`, fuera del repositorio. La licencia se carga
   en el panel (Configuración) y debe ser del RNC de la empresa.

4. **Caja:** se registra contra el servidor con un código que se genera en el panel (Cajas y sincronización).

   ```powershell
   dotnet run --project ConPOS.Caja.Escritorio
   ```

El recorrido completo, con datos de ejemplo y lo que debería verse en cada paso, está en
[`documentacion/MANUAL_PRUEBAS.txt`](documentacion/MANUAL_PRUEBAS.txt).

## Pruebas

```powershell
dotnet test ConPOS.slnx
```

Las pruebas de servidor e integración usan el PostgreSQL de la cadena de `appsettings.json` (o el de la variable de
entorno `ConnectionStrings__PostgresPruebas`). Crean una base `conpos_prueba_*` por clase y la borran al terminar. Sus
respaldos y registros van a una carpeta temporal, no a `C:\ProgramData\ConPOS`. Usan
certificados autofirmados, una DGII simulada y un correo simulado: no se envía nada real.

Incluyen pruebas de concurrencia (varias cajas sin conexión vendiendo el mismo producto) y de carga:
- 20 cajas sincronizando a la vez;
- búsqueda con 50,000 productos en la caja y en el panel.

## Instalación en producción

Los instaladores se arman con `instaladores/empaquetar.ps1`:
- el servidor, como servicio de Windows, con su PostgreSQL;
- la caja, con Velopack, con actualizaciones automáticas desde el servidor.

La guía completa (empaquetar, emitir licencias, instalar, respaldos, restauración y actualizaciones) está en
[`documentacion/MANUAL_INSTALACION.docx`](documentacion/MANUAL_INSTALACION.docx).

## Documentación

| Documento | Contenido |
|---|---|
| [`documentacion/PLAN_CONPOS.txt`](documentacion/PLAN_CONPOS.txt) | Plan, decisiones y flujos de todos los módulos. |
| [`documentacion/ESTADO.md`](documentacion/ESTADO.md) | Estado por fase, qué quedó hecho y pendientes. |
| [`documentacion/ADR/`](documentacion/ADR/) | Decisiones de arquitectura (19 ADR). |
| [`documentacion/MANUAL_PRUEBAS.txt`](documentacion/MANUAL_PRUEBAS.txt) | Manual de pruebas del sistema completo, paso a paso. |
| [`documentacion/MANUAL_INSTALACION.docx`](documentacion/MANUAL_INSTALACION.docx) | Guía completa: empaquetar, emitir licencias, instalar y mantener. |
| [`documentacion/PLAN_PROMOCIONES.txt`](documentacion/PLAN_PROMOCIONES.txt) | Diseño de promociones y kits. |
| `documentacion/xsd/`, `documentacion/ejemplos-xml/` | Esquemas y ejemplos oficiales de la DGII. |

## Estado

Las 16 fases del plan están completas. Lo que falta no es código:
- la certificación ante la DGII como emisor electrónico;
- probar los instaladores en un equipo limpio;
- probar con la impresora térmica del negocio;
- el certificado de firma de código.

Varios puntos fiscales están marcados para confirmar con la DGII, como los formatos 606/607 y los plazos (ver ADR 0011 y
0014).

## Seguridad

Nunca se suben al repositorio:
- las cadenas de conexión de los clientes (quedan en el `appsettings.json` de cada servidor instalado);
- los certificados digitales (`documentacion/certificados/` está ignorada);
- la clave privada de licencias.

La caja guarda su credencial protegida con DPAPI. El servidor protege la contraseña del correo con Data Protection.
