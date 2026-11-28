@echo off
rem Double-click to start AirBridge. Extra arguments pass through, e.g. AirBridge.cmd -List
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0AirBridge.ps1" %*
pause
