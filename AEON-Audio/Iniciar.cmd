@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo Compilador do .NET Framework 4.x nao encontrado.
 pause
 exit /b 1
)
echo Compilando AEON Audio 0.6.0...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:assets\audio.ico /out:AEONAudio-setup.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll src\Audio.cs src\Install.cs
if errorlevel 1 (
 echo Falha na compilacao.
 pause
 exit /b 1
)
start "" /wait "%~dp0AEONAudio-setup.exe" --self-test
if errorlevel 1 (
 echo Autotestes falharam.
 if exist audio-test.txt type audio-test.txt
 pause
 exit /b 1
)
type audio-test.txt
start "" /wait "%~dp0AEONAudio-setup.exe" --install
if errorlevel 1 (
 echo Instalacao cancelada. Leia a mensagem acima.
 pause
 exit /b 1
)
echo.
echo AEON Audio 0.6.0 instalado. O Tracker 0.6.0 inicia o modulo quando o Opera estiver aberto.
echo Se a extensao ja esta instalada na pasta fixa, nao precisa recarregar: ela continua compativel.
echo Caso contrario, carregue esta pasta uma unica vez:
echo %LOCALAPPDATA%\AEON\Programs\Audio\extension
echo Nenhuma pagina precisa ficar aberta.
pause
