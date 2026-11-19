# ADR 0001 — Estructura de la solución y nombres de proyectos

**Estado:** aceptada (fase 2)

## Contexto
ConPOS tiene dos aplicaciones (servidor central y caja) que comparten reglas de negocio y contratos.
El estándar de APIs del equipo (skill `dotnet-clean-api`) define 4 capas sin CQRS.

## Decisión
- Prefijos por destino: `ConPOS.Comun.<x>` (compartido), `ConPOS.Servidor.<x>`, `ConPOS.Caja.<x>`.
- Servidor: Clean Architecture de 4 capas con servicios de aplicación (sin CQRS), Minimal APIs, Mapster
  y FluentValidation. La interfaz `/admin` es una capa de presentación más (`ConPOS.Servidor.Interfaz`),
  alojada en el mismo proceso que la API.
- Caja: el mismo patrón (Aplicacion / Infraestructura / Interfaz) más el ejecutable `ConPOS.Caja.Escritorio`.
- Las pruebas van en la carpeta `Pruebas/`, en disco y como carpeta de solución.
- `global.json` fija el SDK de .NET 10, porque en el equipo hay instalados SDK más nuevos.

## Desviaciones del estándar
- `ConPOS.Comun.Contratos` es un proyecto aparte, en lugar de la carpeta `Contratos` del WebApi:
  la caja necesita los mismos Request/Response.
- `ConPOS.Comun.Dominio` lo usan el servidor y la caja, para que precio, ITBIS y conversiones se
  calculen exactamente igual en ambos.
- Prefijos `Comun/Servidor/Caja` y carpeta `Pruebas/`: pedido explícito del usuario.

## Consecuencias
Un cambio en `Comun.Contratos` afecta a la vez a la API y a la caja, así que hay que versionar la API
cuando se rompa la compatibilidad.
