#Requires -RunAsAdministrator
# Restaura la base del servidor desde un respaldo de ConPOS (archivo conpos-AAAAMMDD-HHMMSS.dump, hecho con pg_dump).
# Detiene el servicio, reemplaza el contenido de la base con pg_restore y vuelve a arrancarlo.
# ATENCIÓN: lo registrado después del respaldo se pierde en el servidor; las cajas reenvían lo que aún tengan pendiente.
# Uso: .\restaurar-respaldo.ps1 -Archivo "C:\ProgramData\ConPOS\Servidor\respaldos\conpos-20261120-230000.dump"
param(
    [Parameter(Mandatory = $true)][string]$Archivo,
    [string]$Destino = "$env:ProgramFiles\ConPOS\Servidor"
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $Archivo)) { throw "No existe el archivo '$Archivo'." }

$configuracion = Get-Content (Join-Path $Destino "appsettings.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$partes = @{}
foreach ($par in $configuracion.ConnectionStrings.ConPOS.Split(';')) {
    if ($par -match '^\s*([^=]+)=(.*)$') { $partes[$Matches[1].Trim().ToLowerInvariant()] = $Matches[2] }
}
$pgRestore = Get-ChildItem "$env:ProgramFiles\PostgreSQL\*\bin\pg_restore.exe" -ErrorAction SilentlyContinue |
    Sort-Object { [double]($_.Directory.Parent.Name -replace '[^\d\.]', '') } -Descending | Select-Object -First 1
if (-not $pgRestore) { throw "No se encontró pg_restore.exe (herramientas de PostgreSQL)." }

$respuesta = Read-Host "Se reemplazará la base '$($partes['database'])' por el respaldo $([IO.Path]::GetFileName($Archivo)). Escriba SI para continuar"
if ($respuesta -ne "SI") { Write-Host "Cancelado."; return }

Write-Host "Deteniendo el servicio ConPOS.Servidor..."
Stop-Service -Name "ConPOS.Servidor" -Force -ErrorAction SilentlyContinue

$env:PGPASSWORD = $partes['password']
try {
    $puerto = if ($partes['port']) { $partes['port'] } else { "5432" }
    & $pgRestore.FullName --clean --if-exists --no-owner --no-privileges --single-transaction `
        -h $partes['host'] -p $puerto -U $partes['username'] -d $partes['database'] $Archivo
    if ($LASTEXITCODE -ne 0) { throw "pg_restore terminó con errores (la base quedó como estaba: se usó una sola transacción)." }
}
finally {
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    Start-Service -Name "ConPOS.Servidor"
}
Write-Host "Base restaurada y servicio en ejecución." -ForegroundColor Green
