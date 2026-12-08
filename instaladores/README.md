# Instaladores de ConPOS (para el proveedor)

La guía completa (empaquetar, emitir licencias e instalar) es **[documentacion/MANUAL_INSTALACION.docx](../documentacion/MANUAL_INSTALACION.docx)**:
va dentro del paquete de entrega. Aquí está cómo se genera ese paquete.

## Generar el paquete de una versión

Requisitos en el equipo de desarrollo:
- SDK de .NET 10.
- Velopack CLI: `dotnet tool install -g vpk`.

1. Suba la versión en `Directory.Build.props` (`<Version>1.0.1</Version>`). Velopack no reempaqueta una versión ya generada.
2. Si la nueva versión no admite cajas viejas, ajuste `Sistema:VersionMinimaCaja` en el `appsettings.json` del servidor.
3. Ejecute:
   ```powershell
   instaladores\empaquetar.ps1 [-ParametrosFirma "/a /fd sha256 /tr http://timestamp.digicert.com /td sha256 /f firma.pfx /p <clave>"]
   ```
   - Publica el servidor y la caja (autocontenidos, incluyen .NET).
   - Genera con Velopack `ConPOS.Caja-win-Setup.exe` (instala WebView2 si falta) y los paquetes de actualización.
   - Deja todo en `instaladores\salida\paquete\ConPOS-<versión>\` y en `ConPOS-<versión>.zip`.
   - `-Reemplazar` vuelve a generar una versión que ya existe. Borra el historial local de versiones y con él los paquetes
     delta.
4. Entregue el `.zip` y la licencia del cliente.

Sin `-ParametrosFirma`, el instalador sale sin firma de código y Windows SmartScreen muestra una advertencia. La firma
requiere un certificado de **firma de código** del proveedor. Es distinto del certificado de la DGII de cada empresa, que
nunca se usa para esto.

`instaladores\salida\` no se versiona.

## Scripts

| Script | Dónde se usa |
|---|---|
| `empaquetar.ps1` | Proveedor: arma el paquete completo. |
| `servidor\publicar.ps1`, `caja\publicar.ps1` | Proveedor: publican cada parte (los llama `empaquetar.ps1`). `caja\publicar.ps1 -CarpetaActualizaciones` copia una versión directamente a un servidor. |
| `Instalar-Servidor.cmd` → `servidor\instalar-servidor.ps1` | Cliente: instalación completa del servidor (PostgreSQL, base, servicio, firewall, actualizaciones de cajas). |
| `servidor\instalar-servicio.ps1` | Lo usa el anterior; también sirve para reinstalar solo el servicio. |
| `servidor\restaurar-respaldo.ps1` | Cliente: restaura la base desde un respaldo `.dump`. |
| `servidor\desinstalar-servicio.ps1` | Cliente: quita el servicio (no borra datos). |

## Licencias (solo el proveedor)

La herramienta `ConPOS.Herramientas.Licencias` firma las licencias con la **clave privada del proveedor**. Esa clave nunca va
en el repositorio ni se entrega a los clientes.

```powershell
dotnet run --project ConPOS.Herramientas.Licencias -- emitir --cliente "Ferretería X" --rnc 101000000 --cajas 3 --clave <ruta>\conpos-clave-privada.pem --salida ferreteria-x.conpos
```

La clave pública correspondiente está en `ConPOS.Servidor.Infraestructura/Servicios/ClavesProveedor.cs`.
