@echo off
REM ============================================================================
REM  Repara los permisos de la carpeta de datos de la caja ConPOS.
REM
REM  La base, los logs y los respaldos viven en %ProgramData%\ConPOS\Caja, que es
REM  COMPARTIDA por toda la maquina. Si esa carpeta (o la base) la creo un usuario
REM  distinto -por ejemplo al ejecutar la caja "como administrador" la primera vez-,
REM  los demas usuarios de Windows quedan con solo lectura y la caja se cae con
REM  "attempt to write a readonly database".
REM
REM  Este script le da permiso de MODIFICAR a todos los usuarios (grupo Users) sobre
REM  esa carpeta y todo su contenido. Se corre UNA sola vez por equipo.
REM
REM  USO: clic derecho > "Ejecutar como administrador".
REM ============================================================================

setlocal
set "CARPETA=%ProgramData%\ConPOS\Caja"

REM --- Verificar permisos de administrador ---
net session >nul 2>&1
if %errorlevel% neq 0 (
    echo.
    echo  Debe ejecutar este archivo como ADMINISTRADOR.
    echo  Clic derecho sobre el archivo  ^>  "Ejecutar como administrador".
    echo.
    pause
    exit /b 1
)

if not exist "%CARPETA%" (
    echo.
    echo  No existe la carpeta "%CARPETA%".
    echo  Abra la caja al menos una vez en este equipo y vuelva a correr este script.
    echo.
    pause
    exit /b 1
)

echo.
echo  Ajustando permisos de "%CARPETA%" ...
echo.

REM *S-1-5-32-545 = grupo BUILTIN\Users (funciona en cualquier idioma de Windows).
REM (OI)(CI) = hereda a archivos y subcarpetas.  M = Modificar.  /T recursivo  /C sigue ante errores.
icacls "%CARPETA%" /grant *S-1-5-32-545:(OI)(CI)M /T /C

echo.
echo  Listo. La caja ya puede abrirse con cualquier usuario de Windows de este equipo.
echo.
pause
endlocal
