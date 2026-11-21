#Requires -RunAsAdministrator
# Instalador completo del servidor ConPOS (flujo 3.1): revisa el equipo, instala PostgreSQL si hace falta, crea la base y
# su usuario con una clave aleatoria, instala el servicio de Windows, publica las actualizaciones de las cajas y abre el panel.
#
# Uso (lo llama Instalar-Servidor.cmd, que pide permisos de administrador):
#   .\instalar-servidor.ps1 [-InstaladorPostgres <postgresql-xx-windows-x64.exe>] [-ClaveSuperusuario <SecureString>]
#                           [-Puerto 5080] [-PuertoPostgres 5432] [-BaseDatos conpos] [-Usuario conpos]
# Si se ejecuta de nuevo (actualización), conserva la base, la clave y la configuración existentes.
param(
    [string]$InstaladorPostgres,
    [SecureString]$ClaveSuperusuario,
    [int]$Puerto = 5080,
    [int]$PuertoPostgres = 5432,
    [string]$BaseDatos = "conpos",
    [string]$Usuario = "conpos",
    [string]$Destino = "$env:ProgramFiles\ConPOS\Servidor"
)

$ErrorActionPreference = "Stop"

function Paso([string]$texto) { Write-Host ""; Write-Host "== $texto" -ForegroundColor Cyan }

# Funciona desde el paquete (scripts\ junto a servidor\ y caja\) y desde el repositorio (instaladores\salida\...).
$paquete = Split-Path $PSScriptRoot -Parent
$origenServidor = if (Test-Path (Join-Path $paquete "servidor\ConPOS.Servidor.WebApi.exe")) { Join-Path $paquete "servidor" } else { Join-Path $paquete "salida\servidor" }
$versionesCaja = if (Test-Path (Join-Path $paquete "caja\versiones")) { Join-Path $paquete "caja\versiones" } else { Join-Path $paquete "salida\caja\versiones" }
$instalarServicio = Join-Path $PSScriptRoot "instalar-servicio.ps1"

# ---------------------------------------------------------------- 1. Requisitos del equipo
Paso "Revisando el equipo"
$so = Get-CimInstance Win32_OperatingSystem
if (-not [Environment]::Is64BitOperatingSystem) { throw "ConPOS requiere Windows de 64 bits." }
if ([Environment]::OSVersion.Version.Major -lt 10) { throw "ConPOS requiere Windows 10 u 11 (o Windows Server 2016 o superior)." }
$memoriaGb = [math]::Round($so.TotalVisibleMemorySize / 1MB, 1)
if ($memoriaGb -lt 7.5) { Write-Warning "El equipo tiene $memoriaGb GB de RAM; se recomiendan 8 GB o más para el servidor." }
$disco = Get-PSDrive -Name ($env:SystemDrive.TrimEnd(':'))
if ($disco.Free -lt 5GB) { Write-Warning "Quedan menos de 5 GB libres en $($env:SystemDrive): los respaldos y la base necesitan espacio." }
if (-not (Test-Path (Join-Path $origenServidor "ConPOS.Servidor.WebApi.exe"))) { throw "No se encontró el servidor publicado en '$origenServidor'." }
Write-Host "Windows $($so.Caption), $memoriaGb GB de RAM. Correcto."

# ---------------------------------------------------------------- 2. PostgreSQL
Paso "PostgreSQL"
function Buscar-Psql {
    Get-ChildItem "$env:ProgramFiles\PostgreSQL\*\bin\psql.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [double]($_.Directory.Parent.Name -replace '[^\d\.]', '') } -Descending | Select-Object -First 1
}
$servicioPg = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $servicioPg) {
    if (-not $InstaladorPostgres) {
        throw ("PostgreSQL no está instalado. Descargue el instalador de PostgreSQL 16 o superior para Windows x64 " +
               "(https://www.postgresql.org/download/windows/) y ejecute de nuevo con -InstaladorPostgres <ruta del .exe>.")
    }
    if (-not $ClaveSuperusuario) { $ClaveSuperusuario = Read-Host "Clave para el superusuario 'postgres' (guárdela en un lugar seguro)" -AsSecureString }
    $claveSuper = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($ClaveSuperusuario))
    Write-Host "Instalando PostgreSQL en modo desatendido (tarda unos minutos)..."
    $proceso = Start-Process -FilePath $InstaladorPostgres -Wait -PassThru -ArgumentList @(
        "--mode", "unattended", "--unattendedmodeui", "minimal", "--superpassword", $claveSuper,
        "--serverport", "$PuertoPostgres", "--enable-components", "server,commandlinetools")
    if ($proceso.ExitCode -ne 0) { throw "El instalador de PostgreSQL terminó con el código $($proceso.ExitCode)." }
    $servicioPg = Get-Service -Name "postgresql*" | Select-Object -First 1
}
if ($servicioPg.Status -ne "Running") { Start-Service $servicioPg.Name }
Set-Service -Name $servicioPg.Name -StartupType Automatic
$psql = Buscar-Psql
if (-not $psql) { throw "No se encontró psql.exe: instale las herramientas de línea de comandos de PostgreSQL." }
Write-Host "Servicio $($servicioPg.Name) en ejecución; herramientas en $($psql.Directory.FullName)."

# ---------------------------------------------------------------- 3. Base de datos y usuario (solo la primera vez)
$configuracion = Join-Path $Destino "appsettings.json"
$cadena = $null
if (Test-Path $configuracion) {
    Paso "Actualización: se conserva la base y la configuración existentes"
}
else {
    Paso "Creando la base '$BaseDatos' y el usuario '$Usuario'"
    if (-not $ClaveSuperusuario) { $ClaveSuperusuario = Read-Host "Clave del superusuario 'postgres'" -AsSecureString }
    $claveSuper = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($ClaveSuperusuario))
    # Clave aleatoria solo con letras y números (no rompe la cadena de conexión). Queda en appsettings.json con permisos restringidos.
    $caracteres = [char[]]"ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789"
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $claveConpos = -join ($bytes | ForEach-Object { $caracteres[$_ % $caracteres.Length] })

    $env:PGPASSWORD = $claveSuper
    try {
        $sqlRol = "DO `$`$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '$Usuario') THEN CREATE ROLE $Usuario LOGIN PASSWORD '$claveConpos'; " +
                  "ELSE ALTER ROLE $Usuario LOGIN PASSWORD '$claveConpos'; END IF; END `$`$;"
        & $psql.FullName -h localhost -p $PuertoPostgres -U postgres -d postgres -v ON_ERROR_STOP=1 -q -c $sqlRol
        if ($LASTEXITCODE -ne 0) { throw "No se pudo crear el usuario de la base (¿clave de 'postgres' correcta?)." }
        $existe = & $psql.FullName -h localhost -p $PuertoPostgres -U postgres -d postgres -tA -c "SELECT 1 FROM pg_database WHERE datname = '$BaseDatos'"
        if ($existe -ne "1") {
            & $psql.FullName -h localhost -p $PuertoPostgres -U postgres -d postgres -v ON_ERROR_STOP=1 -q `
                -c "CREATE DATABASE $BaseDatos OWNER $Usuario ENCODING 'UTF8' TEMPLATE template0"
            if ($LASTEXITCODE -ne 0) { throw "No se pudo crear la base '$BaseDatos'." }
        }
    }
    finally {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    }
    $cadena = "Host=localhost;Port=$PuertoPostgres;Database=$BaseDatos;Username=$Usuario;Password=$claveConpos"
    Write-Host "Base y usuario listos. ConPOS crea sus tablas al arrancar."
}

# ---------------------------------------------------------------- 4. Servicio de Windows
Paso "Instalando el servicio ConPOS.Servidor"
$parametros = @{ Origen = $origenServidor; Destino = $Destino; Puerto = $Puerto }
if ($cadena) { $parametros.CadenaConexion = $cadena }
& $instalarServicio @parametros

# ---------------------------------------------------------------- 5. Actualizaciones de las cajas
if (Test-Path $versionesCaja) {
    Paso "Publicando la versión de la caja para las actualizaciones automáticas"
    $actualizaciones = Join-Path $Destino "actualizaciones"
    New-Item -ItemType Directory -Force -Path $actualizaciones | Out-Null
    Copy-Item -Path (Join-Path $versionesCaja "*") -Destination $actualizaciones -Exclude "*Setup.exe", "*Portable.zip" -Force
    Write-Host "Las cajas instaladas se actualizan desde http://<este-equipo>:$Puerto/actualizaciones"
}

# ---------------------------------------------------------------- 6. Verificación
Paso "Verificando"
$estado = $null
for ($i = 0; $i -lt 60 -and -not $estado; $i++) {
    try { $estado = Invoke-RestMethod -Uri "http://localhost:$Puerto/api/sistema/estado" -TimeoutSec 5 } catch { Start-Sleep -Seconds 2 }
}
if (-not $estado) { throw "El servicio no respondió. Revise los registros en C:\ProgramData\ConPOS\Servidor\logs." }
Write-Host "Servidor ConPOS $($estado.version) en ejecución." -ForegroundColor Green

$ips = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" }).IPAddress
Write-Host ""
Write-Host "Listo. Siguientes pasos:" -ForegroundColor Green
Write-Host "  1. Panel: http://localhost:$Puerto/admin (desde otra PC: $(($ips | ForEach-Object { "http://$($_):$Puerto/admin" }) -join ' o '))"
Write-Host "  2. Complete la configuración inicial (empresa, RNC, administrador) y cargue la licencia en Configuración."
Write-Host "  3. En Respaldos indique una segunda carpeta en otro disco o en la red."
Write-Host "  4. En Cajas y sincronización genere un código para cada caja e instale ConPOS.Caja-win-Setup.exe en ellas."
Start-Process "http://localhost:$Puerto/admin"
