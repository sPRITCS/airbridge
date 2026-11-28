@echo off
rem Double-click to build AirBridge.exe. Add -Package to also make dist\AirBridge.zip.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
if errorlevel 1 pause
