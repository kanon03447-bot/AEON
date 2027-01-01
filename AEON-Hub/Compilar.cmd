@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:AEONHub.exe /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll src\Core.cs src\App.cs src\Tests.cs
if errorlevel 1 exit /b 1
start "" /wait "%~dp0AEONHub.exe" --self-test
set RESULT=%ERRORLEVEL%
if exist hub-test.txt type hub-test.txt
exit /b %RESULT%
