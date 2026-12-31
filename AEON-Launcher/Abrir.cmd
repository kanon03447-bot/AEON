@echo off
setlocal
set "APP=%LOCALAPPDATA%\AEON\Programs\Launcher\AEONLauncher.exe"
if not exist "%APP%" (
 call "%~dp0Iniciar.cmd"
 exit /b
)
start "" "%APP%"
