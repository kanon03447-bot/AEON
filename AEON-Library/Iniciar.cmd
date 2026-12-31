@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Atualizar.ps1"
if errorlevel 1 (
 echo O AEON nao foi atualizado. Leia o erro acima.
 pause
 exit /b 1
)
exit /b 0
