@echo off
setlocal
set "MONITOR=%LOCALAPPDATA%\AEON\Programs\Tracker\AEONMonitor.exe"
if not exist "%MONITOR%" (
 call "%~dp0Iniciar.cmd"
 exit /b
)
start "" "%MONITOR%"
exit /b 0
