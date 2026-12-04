@echo off
cd /d "%~dp0"
if not exist "dist\Michi.exe" powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if not exist "dist\Michi.exe" (
  echo No se pudo iniciar Michi.
  pause
  exit /b 1
)
start "" "%~dp0dist\Michi.exe"
