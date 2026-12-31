@echo off
cd /d "%LOCALAPPDATA%\AEON"
start "" powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "%LOCALAPPDATA%\AEON\Programs\Hub\Hub.ps1"
