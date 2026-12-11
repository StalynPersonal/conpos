# Publica la caja ConPOS y genera con Velopack el instalador Setup.exe y los paquetes de actualización.
# El Setup.exe instala WebView2 Runtime si falta (Windows 10); en Windows 11 ya viene.
# Uso: .\publicar.ps1 [-Version 1.0.0] [-CarpetaActualizaciones "C:\Program Files\ConPOS\Servidor\actualizaciones"]
#      [-ParametrosFirma "/a /fd sha256 /tr http://timestamp.digicert.com /td sha256 /f certificado.pfx /p clave"]
# Sin -Version se usa la de Directory.Build.props.
param(
    [string]$Version,
    [string]$CarpetaActualizaciones,
    [string]$ParametrosFirma,
    # Vuelve a generar una versión que ya existe (borra el historial local de versiones y con él los paquetes delta).
    [switch]$Reemplazar
)

$ErrorActionPreference = "Stop"
$raiz = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$publicado = Join-Path $PSScriptRoot "..\salida\caja\publicado"
$versiones = Join-Path $PSScriptRoot "..\salida\caja\versiones"

if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $raiz "Directory.Build.props") -Raw)).Project.PropertyGroup.Version
}

if (Test-Path $publicado) { Remove-Item $publicado -Recurse -Force }
dotnet publish (Join-Path $raiz "ConPOS.Caja.Escritorio\ConPOS.Caja.Escritorio.csproj") `
    -c Release -r win-x64 --self-contained true -p:Version=$Version -o $publicado
if ($LASTEXITCODE -ne 0) { throw "Falló la publicación de la caja." }
Write-Host "Caja $Version publicada en $((Resolve-Path $publicado).Path)" -ForegroundColor Green

if (Get-ChildItem $versiones -Filter "ConPOS.Caja-$Version-*full.nupkg" -ErrorAction SilentlyContinue) {
    if (-not $Reemplazar) {
        throw "La versión $Version ya está empaquetada en '$versiones'. Suba la versión (Directory.Build.props) o use -Reemplazar."
    }
    Remove-Item $versiones -Recurse -Force
}

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    throw "Velopack CLI no está instalado. Instálelo con: dotnet tool install -g vpk"
}

# Velopack mueve el instalador a este directorio al final; debe existir (si -Reemplazar lo borró, se recrea).
New-Item -ItemType Directory -Force -Path $versiones | Out-Null

$icono = Join-Path $raiz "ConPOS.Caja.Escritorio\Recursos\icono-ConPOS.ico"
$argumentos = @(
    "pack", "--packId", "ConPOS.Caja", "--packVersion", $Version, "--packDir", $publicado,
    "--mainExe", "ConPOS.Caja.Escritorio.exe", "--packTitle", "ConPOS Caja", "--packAuthors", "ConPOS",
    # Coincide con el 'dotnet publish -r win-x64' de arriba; sin esto Velopack asume x86.
    "--runtime", "win-x64",
    "--framework", "webview2", "--outputDir", $versiones
)
if (Test-Path $icono) { $argumentos += @("--icon", $icono) }  # icono del instalador y de los accesos directos
if ($ParametrosFirma) {
    # Firma de código con signtool (el certificado lo aporta el proveedor; sin firma, Windows SmartScreen advierte).
    $argumentos += @("--signParams", $ParametrosFirma)
}
else {
    Write-Warning "Instalador sin firma de código: Windows SmartScreen mostrará una advertencia al ejecutarlo."
}

vpk @argumentos
if ($LASTEXITCODE -ne 0) { throw "Falló el empaquetado con Velopack." }
Write-Host "Instalador y paquetes en $((Resolve-Path $versiones).Path)" -ForegroundColor Green

if ($CarpetaActualizaciones) {
    # El servidor publica esta carpeta en /actualizaciones; las cajas instaladas se actualizan desde ahí.
    New-Item -ItemType Directory -Force -Path $CarpetaActualizaciones | Out-Null
    Copy-Item -Path (Join-Path $versiones "*") -Destination $CarpetaActualizaciones -Force
    Write-Host "Versiones copiadas a $CarpetaActualizaciones" -ForegroundColor Green
}
