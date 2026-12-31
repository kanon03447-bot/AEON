@echo off
cd /d "%~dp0"
if not exist AEONTracker.exe goto compile
if not exist AEONMonitor.exe goto compile
goto test
:compile
call Compilar.cmd
if errorlevel 1 exit /b 1
:test
start "" /wait "%~dp0AEONTracker.exe" --self-test
set RESULT=%ERRORLEVEL%
if exist self-test.txt type self-test.txt
if not "%RESULT%"=="0" goto done
start "" /wait "%~dp0AEONMonitor.exe" --self-test
set RESULT=%ERRORLEVEL%
if exist monitor-test.txt type monitor-test.txt
:done
echo Codigo de saida: %RESULT%
pause
exit /b %RESULT%
