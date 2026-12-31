@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo Compilador do .NET Framework 4.x nao encontrado.
 echo Verifique se o .NET Framework 4.8 ou 4.8.1 esta instalado no Windows.
 pause
 exit /b 1
)
echo Compilando AEON Tracker para Windows x64...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /checked- /codepage:65001 /win32icon:assets\tracker.ico /out:AEONTracker.exe /reference:System.Management.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll src\Core.cs src\Catalog.cs src\Windows.cs src\Ledger.cs src\ApplicationLedger.cs src\Modules.cs src\Deck.cs src\OverlayContract.cs src\PassiveWindow.cs src\VaultWire.cs src\VaultDispatch.cs src\ConsoleHost.cs src\Return.cs src\App.cs src\SelfTest.cs src\Appearance.cs
if errorlevel 1 (
 echo Erro de compilacao. Feche o AEON se ja estiver rodando.
 pause
 exit /b 1
)
echo Compilando painel independente...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /checked- /codepage:65001 /win32icon:assets\monitor.ico /out:AEONMonitor.exe /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll src\Core.cs src\Dashboard.cs src\Appearance.cs
if errorlevel 1 (
 echo Erro de compilacao do painel. Feche o painel se estiver aberto.
 pause
 exit /b 1
)
echo Executando autotestes...
start "" /wait "%~dp0AEONTracker.exe" --self-test
if errorlevel 1 (
 echo Os autotestes falharam. Consulte self-test.txt.
 if exist self-test.txt type self-test.txt
 pause
 exit /b 1
)
if exist self-test.txt type self-test.txt
start "" /wait "%~dp0AEONMonitor.exe" --self-test
if errorlevel 1 (
 echo Os autotestes do painel falharam.
 if exist monitor-test.txt type monitor-test.txt
 pause
 exit /b 1
)
if exist monitor-test.txt type monitor-test.txt
echo AEON Tracker e painel compilados; autotestes aprovados.
exit /b 0
