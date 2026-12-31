$ErrorActionPreference='Stop'
try {
 Push-Location $PSScriptRoot
 try{
  $csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
  if(!(Test-Path -LiteralPath $csc)){throw '.NET Framework 4.8 necessario.'}
  & $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:assets\audio.ico /out:AEONAudio-setup.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll src\Audio.cs src\Install.cs
  if($LASTEXITCODE -ne 0){throw 'Falha na compilacao.'}
  $p=Start-Process -FilePath (Join-Path $PSScriptRoot 'AEONAudio-setup.exe') -ArgumentList '--self-test' -Wait -PassThru
  if($p.ExitCode -ne 0){throw 'Falha nos autotestes Audio.'}
  $p=Start-Process -FilePath (Join-Path $PSScriptRoot 'AEONAudio-setup.exe') -ArgumentList '--install' -Wait -PassThru
  if($p.ExitCode -ne 0){throw 'Falha na instalacao Audio.'}
 }finally{Pop-Location}
 exit 0
}catch{Write-Host "ERRO: $($_.Exception.Message)";exit 1}
