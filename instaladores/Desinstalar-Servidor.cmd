@echo off
rem Desinstalador del servicio ConPOS.Servidor: pide permisos de administrador y ejecuta
rem scripts\desinstalar-servicio.ps1. Detiene y elimina el servicio; NO borra archivos, base de datos ni logs.
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -ExecutionPolicy Bypass -NoExit -File \"%~dp0scripts\desinstalar-servicio.ps1\"'"
