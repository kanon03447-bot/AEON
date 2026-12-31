@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo .NET Framework 4.8 ou 4.8.1 necessario.
 pause
 exit /b 1
)
echo Compilando AEON Vault...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:assets\vault.ico /out:AEONVault.exe /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll src\VaultWire.cs src\Discovery.cs src\Engine.cs src\Input.cs src\App.cs src\VaultTests.cs
if errorlevel 1 exit /b 1
start "" /wait "%~dp0AEONVault.exe" --self-test
set "TESTEXIT=%ERRORLEVEL%"
if exist vault-test.txt type vault-test.txt
if not "%TESTEXIT%"=="0" exit /b 1
exit /b 0
