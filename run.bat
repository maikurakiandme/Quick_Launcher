@echo off
title Quick Launcher
cd /d "%~dp0"
echo.
echo ===== Quick Launcher =====
echo Working dir: %cd%
echo.
echo Running PowerShell script...
echo.

powershell -ExecutionPolicy Bypass -NoProfile -File "launcher.ps1"

echo.
echo ===== Done (exit code: %errorlevel%) =====
echo Log written to: %cd%\launcher.log
echo.
pause
