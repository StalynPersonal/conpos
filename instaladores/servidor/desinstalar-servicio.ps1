#Requires -RunAsAdministrator
# Detiene y elimina el servicio ConPOS.Servidor. No borra archivos, base de datos ni logs.
$ErrorActionPreference = "Stop"
$nombre = "ConPOS.Servidor"

$servicio = Get-Service -Name $nombre -ErrorAction SilentlyContinue
if (-not $servicio) {
    Write-Host "El servicio $nombre no está instalado."
    return
}

if ($servicio.Status -ne "Stopped") { Stop-Service -Name $nombre -Force }
sc.exe delete $nombre | Out-Null
Get-NetFirewallRule -DisplayName "ConPOS Servidor" -ErrorAction SilentlyContinue | Remove-NetFirewallRule

Write-Host "Servicio $nombre eliminado." -ForegroundColor Green
