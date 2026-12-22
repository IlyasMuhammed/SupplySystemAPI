@echo off
rem Double-click this file to install SMS Pharmacy, or to update it to the version in this folder.
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -Verb RunAs -FilePath '%~f0'" & exit /b)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-SMS.ps1"
echo.
pause
