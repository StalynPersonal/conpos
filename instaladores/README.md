# Instaladores de ConPOS (versión básica, fase 2)

El instalador final con asistente (licencia, empresa, registro de caja) llega en la fase 14.
Por ahora hay scripts de PowerShell para publicar e instalar.

## Servidor

1. En el equipo de desarrollo: `instaladores\servidor\publicar.ps1`
   (deja todo en `instaladores\salida\servidor`; incluye .NET, no hace falta instalarlo en el servidor).
2. Copiar `instaladores\` al equipo servidor.
3. En el servidor, PowerShell **como administrador**: `instaladores\servidor\instalar-servicio.ps1`
   - Instala en `C:\Program Files\ConPOS\Servidor`.
   - Crea el servicio de Windows `ConPOS.Servidor` (inicio automático y reinicio si falla).
   - Abre el puerto 5080 en el firewall para redes privadas y de dominio.
   - Al actualizar, conserva el `appsettings.json` existente.
4. Panel: `http://<ip-del-servidor>:5080/admin`
5. Logs: `C:\ProgramData\ConPOS\Servidor\logs`

Para quitarlo: `desinstalar-servicio.ps1` (no borra archivos ni datos).

PostgreSQL se instala aparte como servicio de Windows (fase 3).

## Caja

1. Instalar una vez la herramienta de Velopack: `dotnet tool install -g vpk`
2. `instaladores\caja\publicar.ps1 -Version 0.1.0`
   genera `instaladores\salida\caja\versiones\ConPOS.Caja-win-Setup.exe` y los paquetes de actualización.
3. Ejecutar el `Setup.exe` en cada caja. Luego ajustar `UrlServidor` y `UrlActualizaciones`
   en el `appsettings.json` de la instalación (el asistente de registro de caja llega en la fase 5).
4. Logs: `C:\ProgramData\ConPOS\Caja\logs`

### Publicar una actualización para las cajas

```powershell
instaladores\caja\publicar.ps1 -Version 0.2.0 -CarpetaActualizaciones "C:\Program Files\ConPOS\Servidor\actualizaciones"
```

El servidor publica esa carpeta en `http://<servidor>:5080/actualizaciones` y cada caja instalada
detecta y aplica la versión nueva desde ahí (nunca durante una venta).

La caja necesita **WebView2 Runtime**: viene con Windows 11; en Windows 10 hay que instalarlo.
