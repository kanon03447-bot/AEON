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
echo Compilando AEON Launcher em tela cheia...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:assets\launcher.ico /out:AEONLauncher.exe /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll src\Contract.cs src\Catalog.cs src\AchievementData.cs src\AchievementView.cs src\Deck.cs src\PassiveWindow.cs src\VaultWire.cs src\Launcher.cs src\Art.cs src\Screen.cs src\DeckTests.cs
if errorlevel 1 (
 echo Erro de compilacao do Launcher.
 pause
 exit /b 1
)
echo Executando autotestes...
start "" /wait "%~dp0AEONLauncher.exe" --self-test
if errorlevel 1 (
 echo Os autotestes do Launcher falharam.
 if exist launcher-test.txt type launcher-test.txt
 pause
 exit /b 1
)
if exist launcher-test.txt type launcher-test.txt
exit /b 0
