#Requires -RunAsAdministrator
# Instala o actualiza el servidor ConPOS como servicio de Windows (arranca solo al encender el equipo).
# Uso: .\instalar-servicio.ps1 -CadenaConexion "Host=localhost;Port=5432;Database=conpos;Username=conpos;Password=..."
#      [-Origen <carpeta publicada>] [-Destino <carpeta de instalación>] [-Puerto 5080]
# -CadenaConexion es obligatoria la primera vez; al actualizar se conserva la configuración existente.
param(
    [string]$CadenaConexion,
    [string]$Origen = (Join-Path $PSScriptRoot "..\salida\servidor"),
    [string]$Destino = "$env:ProgramFiles\ConPOS\Servidor",
    [int]$Puerto = 5080
)

$ErrorActionPreference = "Stop"
$nombre = "ConPOS.Servidor"
$exe = Join-Path $Destino "ConPOS.Servidor.WebApi.exe"

if (-not (Test-Path (Join-Path $Origen "ConPOS.Servidor.WebApi.exe"))) {
    throw "No se encontró el servidor publicado en '$Origen'. Ejecute primero publicar.ps1."
}

$servicio = Get-Service -Name $nombre -ErrorAction SilentlyContinue
if ($servicio -and $servicio.Status -ne "Stopped") {
    Write-Host "Deteniendo el servicio..."
    Stop-Service -Name $nombre -Force
}

# Copiar archivos. Si ya existe una instalación, se conserva su appsettings.json (configuración del cliente).
New-Item -ItemType Directory -Force -Path $Destino | Out-Null
$conservarConfig = Test-Path (Join-Path $Destino "appsettings.json")
if (-not $conservarConfig -and -not $CadenaConexion) {
    throw "Primera instalación: indique -CadenaConexion con los datos de PostgreSQL."
}
Get-ChildItem -Path $Origen | Where-Object { -not ($conservarConfig -and $_.Name -eq "appsettings.json") } |
    Copy-Item -Destination $Destino -Recurse -Force

if ($CadenaConexion) {
    $rutaConfig = Join-Path $Destino "appsettings.json"
    $config = Get-Content $rutaConfig -Raw -Encoding UTF8 | ConvertFrom-Json
    $config.ConnectionStrings.ConPOS = $CadenaConexion
    [IO.File]::WriteAllText($rutaConfig, ($config | ConvertTo-Json -Depth 10), (New-Object Text.UTF8Encoding($false)))
    # Solo administradores y el servicio pueden leer la configuración (contiene la clave de la base).
    icacls $rutaConfig /inheritance:r /grant:r "*S-1-5-32-544:F" "*S-1-5-18:R" | Out-Null
    Write-Host "Cadena de conexión guardada en appsettings.json"
}

if (-not $servicio) {
    Write-Host "Creando el servicio $nombre..."
    New-Service -Name $nombre `
        -BinaryPathName "`"$exe`" --urls http://*:$Puerto" `
        -DisplayName "ConPOS Servidor" `
        -Description "Servidor central de ConPOS: API para las cajas y panel de administración." `
        -StartupType Automatic | Out-Null

    # Si el servicio se cae, Windows lo reinicia al minuto.
    sc.exe failure $nombre reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
}

if (-not (Get-NetFirewallRule -DisplayName "ConPOS Servidor" -ErrorAction SilentlyContinue)) {
    Write-Host "Abriendo el puerto $Puerto en el firewall (redes privadas y de dominio)..."
    New-NetFirewallRule -DisplayName "ConPOS Servidor" -Direction Inbound -Protocol TCP `
        -LocalPort $Puerto -Action Allow -Profile Domain, Private | Out-Null
}

Start-Service -Name $nombre
Write-Host "Servidor ConPOS instalado. Panel: http://localhost:$Puerto/admin" -ForegroundColor Green
