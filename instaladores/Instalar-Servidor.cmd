@echo off
rem Instalador del servidor ConPOS: pide permisos de administrador y ejecuta scripts\instalar-servidor.ps1.
rem Si PostgreSQL no está instalado, arrastre su instalador sobre este archivo o páselo como primer argumento.
set "INSTALADOR_PG=%~1"
if "%INSTALADOR_PG%"=="" (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -ExecutionPolicy Bypass -NoExit -File \"%~dp0scripts\instalar-servidor.ps1\"'"
) else (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -ExecutionPolicy Bypass -NoExit -File \"%~dp0scripts\instalar-servidor.ps1\" -InstaladorPostgres \"%INSTALADOR_PG%\"'"
)
