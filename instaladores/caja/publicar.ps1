# Publica la caja ConPOS y, si está instalado Velopack (vpk), genera el instalador Setup.exe
# y los paquetes de actualización.
# Uso: .\publicar.ps1 -Version 0.1.0 [-CarpetaActualizaciones "C:\Program Files\ConPOS\Servidor\actualizaciones"]
param(
    [string]$Version = "0.1.0",
    [string]$CarpetaActualizaciones
)

$ErrorActionPreference = "Stop"
$raiz = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$publicado = Join-Path $PSScriptRoot "..\salida\caja\publicado"
$versiones = Join-Path $PSScriptRoot "..\salida\caja\versiones"

dotnet publish (Join-Path $raiz "ConPOS.Caja.Escritorio\ConPOS.Caja.Escritorio.csproj") `
    -c Release -r win-x64 --self-contained true -p:Version=$Version -o $publicado
if ($LASTEXITCODE -ne 0) { throw "Falló la publicación de la caja." }
Write-Host "Caja publicada en $((Resolve-Path $publicado).Path)" -ForegroundColor Green

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    Write-Warning "Velopack CLI no está instalado; no se generó Setup.exe. Instálelo con: dotnet tool install -g vpk"
    return
}

vpk pack --packId ConPOS.Caja --packVersion $Version --packDir $publicado `
    --mainExe ConPOS.Caja.Escritorio.exe --packTitle "ConPOS Caja" --outputDir $versiones
if ($LASTEXITCODE -ne 0) { throw "Falló el empaquetado con Velopack." }
Write-Host "Instalador y paquetes en $((Resolve-Path $versiones).Path)" -ForegroundColor Green

if ($CarpetaActualizaciones) {
    # El servidor publica esta carpeta en /actualizaciones; las cajas instaladas se actualizan desde ahí.
    Copy-Item -Path (Join-Path $versiones "*") -Destination $CarpetaActualizaciones -Force
    Write-Host "Versiones copiadas a $CarpetaActualizaciones" -ForegroundColor Green
}
