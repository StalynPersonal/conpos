# Publica el servidor ConPOS (API + panel /admin) listo para copiar al equipo servidor.
# Resultado: instaladores\salida\servidor
# Uso: .\publicar.ps1 [-Version 1.0.0]  (sin -Version se usa la de Directory.Build.props)
param(
    [string]$Configuracion = "Release",
    [string]$Version
)

$ErrorActionPreference = "Stop"
$raiz = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$salida = Join-Path $PSScriptRoot "..\salida\servidor"
if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $raiz "Directory.Build.props") -Raw)).Project.PropertyGroup.Version
}
if (Test-Path $salida) { Remove-Item $salida -Recurse -Force }

dotnet publish (Join-Path $raiz "ConPOS.Servidor.WebApi\ConPOS.Servidor.WebApi.csproj") `
    -c $Configuracion -r win-x64 --self-contained true -p:Version=$Version -o $salida
if ($LASTEXITCODE -ne 0) { throw "Falló la publicación del servidor." }

Write-Host "Servidor publicado en $((Resolve-Path $salida).Path)" -ForegroundColor Green
