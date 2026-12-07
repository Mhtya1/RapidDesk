@echo off
cd /d "%~dp0"
if exist "RapidDesk-Trial\RapidDesk.exe" (
  start "" "%~dp0RapidDesk-Trial\RapidDesk.exe"
  exit /b 0
)
if not exist ".trial\RapidDesk.exe" (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build.ps1"
  if errorlevel 1 (pause & exit /b 1)
)
start "" "%~dp0.trial\RapidDesk.exe"
