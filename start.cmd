@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "try { $exe = & '.\build.ps1'; Start-Process -FilePath $exe -WindowStyle Hidden } catch { Write-Host $_; exit 1 }"
if errorlevel 1 (pause & exit /b 1)
