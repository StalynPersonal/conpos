# ADR 0003 — Actualizaciones automáticas de la caja con Velopack

**Estado:** aceptada (fase 2, base)

## Contexto
Las cajas se instalan en varios negocios y en varias PC. Hay que actualizarlas sin visitar cada equipo,
sin depender de internet (todo es on-premise) y sin interrumpir ventas.

## Decisión
- Instalador y actualizaciones con **Velopack** (`vpk pack` genera `Setup.exe` y paquetes delta).
- El servidor publica la carpeta `actualizaciones` en `http://<servidor>:5080/actualizaciones`.
- La caja usa `IActualizadorAplicacion` (implementado con Velopack en `ConPOS.Caja.Infraestructura`).
- `GET /api/sistema/estado` informa la `VersionMinimaCaja`; si la caja es más vieja, se le avisa.
  A partir de la fase 9, una caja desactualizada no podrá sincronizar, pero seguirá vendiendo.
- Las actualizaciones se aplican al cerrar el turno o al reiniciar, nunca durante una venta.

## Consecuencias
- Velopack instala por usuario, en `%LocalAppData%`. Hay que revisarlo en la fase 14 si hace falta
  instalar para todos los usuarios.
- Las migraciones de SQLite deben aplicarse automáticamente al iniciar la versión nueva (fase 3).
