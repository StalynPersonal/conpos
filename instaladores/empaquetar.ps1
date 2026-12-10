# Arma el paquete de entrega de una versión de ConPOS: publica el servidor y la caja, y deja todo en
# instaladores\salida\paquete\ConPOS-<versión>\ y en un .zip listo para copiar al cliente.
#
#   ConPOS-1.0.0\
#     Instalar-Servidor.cmd        instalador del servidor (pide permisos de administrador)
#     Desinstalar-Servidor.cmd     detiene y elimina el servicio (pide permisos de administrador)
#     LEEME.txt
#     scripts\                     instalar-servidor, instalar-servicio, desinstalar-servicio, restaurar-respaldo
#     servidor\                    servidor publicado (incluye .NET)
#     caja\ConPOS.Caja-win-Setup.exe   instalador de cada caja
#     caja\versiones\              paquetes de actualización (el instalador del servidor los publica)
#     documentacion\              manuales de usuario: instalación, caja y servidor (la guía del proveedor NO va aquí)
#
# Uso: .\empaquetar.ps1 [-Version 1.0.0] [-ParametrosFirma "..."] [-Reemplazar]
param(
    [string]$Version,
    [string]$ParametrosFirma,
    [switch]$Reemplazar
)

$ErrorActionPreference = "Stop"
$raiz = Resolve-Path (Join-Path $PSScriptRoot "..")
if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $raiz "Directory.Build.props") -Raw)).Project.PropertyGroup.Version
}

& (Join-Path $PSScriptRoot "servidor\publicar.ps1") -Version $Version
$caja = @{ Version = $Version }
if ($ParametrosFirma) { $caja.ParametrosFirma = $ParametrosFirma }
if ($Reemplazar) { $caja.Reemplazar = $true }
& (Join-Path $PSScriptRoot "caja\publicar.ps1") @caja

$salida = Join-Path $PSScriptRoot "salida\paquete"
$carpeta = Join-Path $salida "ConPOS-$Version"
if (Test-Path $carpeta) { Remove-Item $carpeta -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $carpeta "scripts"), (Join-Path $carpeta "caja\versiones"), (Join-Path $carpeta "documentacion") | Out-Null

Copy-Item (Join-Path $PSScriptRoot "Instalar-Servidor.cmd") $carpeta
Copy-Item (Join-Path $PSScriptRoot "Desinstalar-Servidor.cmd") $carpeta
Copy-Item (Join-Path $PSScriptRoot "servidor\*.ps1") -Exclude "publicar.ps1" -Destination (Join-Path $carpeta "scripts")
Copy-Item (Join-Path $PSScriptRoot "salida\servidor") (Join-Path $carpeta "servidor") -Recurse
$versiones = Join-Path $PSScriptRoot "salida\caja\versiones"
# Para las actualizaciones bastan los paquetes .nupkg y los índices (sin otro Setup.exe ni el Portable.zip).
Copy-Item (Join-Path $versiones "*") (Join-Path $carpeta "caja\versiones") -Exclude "*Setup.exe", "*Portable.zip"
Copy-Item (Join-Path $versiones "ConPOS.Caja-win-Setup.exe") (Join-Path $carpeta "caja")
# Solo los manuales de usuario (instalación, caja y servidor). La guía del proveedor y el manual de pruebas NO se entregan.
foreach ($manual in "MANUAL_INSTALACION.docx", "MANUAL_CAJA.docx", "MANUAL_SERVIDOR.docx") {
    Copy-Item (Join-Path $raiz "documentacion\$manual") (Join-Path $carpeta "documentacion")
}

$leeme = @"
ConPOS $Version

1. Servidor: ejecute Instalar-Servidor.cmd en el equipo servidor (pide permisos de administrador).
   Si PostgreSQL no está instalado, arrastre su instalador (postgresql-xx-windows-x64.exe) sobre Instalar-Servidor.cmd.
2. Cajas: ejecute caja\ConPOS.Caja-win-Setup.exe en cada caja y regístrela con un código del panel.

Para desinstalar el servicio del servidor: ejecute Desinstalar-Servidor.cmd (pide permisos de administrador).
No borra archivos, base de datos ni logs.

Manuales en la carpeta documentacion:
- MANUAL_INSTALACION.docx: cómo instalar el servidor y las cajas.
- MANUAL_CAJA.docx: cómo usar la caja (para el cajero).
- MANUAL_SERVIDOR.docx: cómo usar el panel (para el administrador).
"@
[IO.File]::WriteAllText((Join-Path $carpeta "LEEME.txt"), $leeme, (New-Object Text.UTF8Encoding($true)))

$zip = Join-Path $salida "ConPOS-$Version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $carpeta -DestinationPath $zip
Write-Host "Paquete listo: $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)" -ForegroundColor Green
