@echo off
rem Quick Launcher - PowerShell entry point
rem
rem Execution policy: we first try the machine's own policy (RemoteSigned allows
rem a locally cloned, unsigned script). Only if the script never started do we
rem retry with Bypass - that keeps the "policy blocked" case working without
rem silently disabling the policy for everything else.
setlocal
title Quick Launcher
cd /d "%~dp0"

echo.
echo ===== Quick Launcher =====
echo Working dir: %cd%
echo.
echo Running PowerShell script...
echo.

for %%I in ("%cd%\launcher.log") do set "LOGTIME_BEFORE=%%~tI"
powershell -NoProfile -ExecutionPolicy RemoteSigned -File "launcher.ps1"
for %%I in ("%cd%\launcher.log") do set "LOGTIME_AFTER=%%~tI"

if not "%LOGTIME_BEFORE%"=="%LOGTIME_AFTER%" goto :done

echo.
echo [INFO] Script did not start - retrying with ExecutionPolicy Bypass...
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "launcher.ps1"

:done
echo.
echo ===== Done (exit code: %errorlevel%) =====
echo Log written to: %cd%\launcher.log
echo.
pause
