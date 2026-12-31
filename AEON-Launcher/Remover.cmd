@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Atualizar.ps1" -Remove
if errorlevel 1 (
 echo O Launcher nao foi removido. Leia o erro acima.
 pause
 exit /b 1
)
exit /b 0
