@echo off
rem Started by Windows at every boot (scheduled task "SMS Pharmacy"). Starts SMS again if it ever stops,
rem for example when SQL Server was not ready yet.
cd /d "%~dp0App"
:again
for %%F in ("%~dp0Logs\sms.log") do if %%~zF GTR 20000000 move /y "%~dp0Logs\sms.log" "%~dp0Logs\sms.old.log" >nul
echo ==== %DATE% %TIME% starting >> "%~dp0Logs\sms.log"
SMS.API.exe >> "%~dp0Logs\sms.log" 2>&1
ping -n 11 127.0.0.1 >nul
goto again
