# Publica el servidor ConPOS (API + panel /admin) listo para copiar al equipo servidor.
# Resultado: instaladores\salida\servidor
param(
    [string]$Configuracion = "Release"
)

$ErrorActionPreference = "Stop"
$raiz = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$salida = Join-Path $PSScriptRoot "..\salida\servidor"

dotnet publish (Join-Path $raiz "ConPOS.Servidor.WebApi\ConPOS.Servidor.WebApi.csproj") `
    -c $Configuracion -r win-x64 --self-contained true -o $salida
if ($LASTEXITCODE -ne 0) { throw "Falló la publicación del servidor." }

Write-Host "Servidor publicado en $((Resolve-Path $salida).Path)" -ForegroundColor Green
