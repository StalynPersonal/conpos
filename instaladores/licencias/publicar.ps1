# Publica la herramienta de licencias del PROVEEDOR como un solo ConPOS-Licencias.exe (no necesita .NET instalado).
# NO forma parte del paquete que se entrega a los clientes: es solo para quien emite las licencias.
# Uso: .\publicar.ps1
# Resultado: instaladores\salida\licencias\ConPOS-Licencias.exe. Se abre con doble clic y pregunta los datos.

$ErrorActionPreference = "Stop"
$raiz = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$salida = Join-Path $PSScriptRoot "..\salida\licencias"

if (Test-Path $salida) { Remove-Item $salida -Recurse -Force }
dotnet publish (Join-Path $raiz "ConPOS.Herramientas.Licencias\ConPOS.Herramientas.Licencias.csproj") `
    -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -o $salida
if ($LASTEXITCODE -ne 0) { throw "Falló la publicación de la herramienta de licencias." }

Write-Host "Herramienta de licencias publicada: $((Resolve-Path (Join-Path $salida 'ConPOS-Licencias.exe')).Path)" -ForegroundColor Green
Write-Host "Las claves y las licencias quedan en %USERPROFILE%\ConPOS-Proveedor (fuera de esta carpeta)." -ForegroundColor Yellow
