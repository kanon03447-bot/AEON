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
echo Compilando AEON Library ...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:assets\library.ico /out:AEONLibrary.exe /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Security.dll src\Core.cs src\Catalog.cs src\AchievementData.cs src\AchievementSync.cs src\Sync.cs src\LibraryApp.cs src\LibraryTests.cs
if errorlevel 1 (
 echo Erro de compilacao do Library.
 pause
 exit /b 1
)
echo Executando autotestes...
start "" /wait "%~dp0AEONLibrary.exe" --self-test
if errorlevel 1 (
 echo Os autotestes do Library falharam.
 if exist library-test.txt type library-test.txt
 pause
 exit /b 1
)
if exist library-test.txt type library-test.txt
exit /b 0
