@echo off
rem Double-click to publish SMS for pharmacies. Makes the SMS-Setup folder and SMS-Setup.zip in the main folder of the code.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build-Package.ps1" -Zip
echo.
pause
