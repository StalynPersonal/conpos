#Requires -RunAsAdministrator
# Instala o actualiza el servidor ConPOS como servicio de Windows (arranca solo al encender el equipo).
# Uso: .\instalar-servicio.ps1 [-Origen <carpeta publicada>] [-Destino <carpeta de instalación>] [-Puerto 5080]
param(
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
Get-ChildItem -Path $Origen | Where-Object { -not ($conservarConfig -and $_.Name -eq "appsettings.json") } |
    Copy-Item -Destination $Destino -Recurse -Force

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
