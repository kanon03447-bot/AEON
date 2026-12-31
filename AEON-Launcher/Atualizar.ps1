# AEON Launcher, per-user installation for Windows PowerShell 5.1.
param([switch]$Remove)
$ErrorActionPreference='Stop'
$source=[IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$programRoot=Join-Path $env:LOCALAPPDATA 'AEON\Programs'
$target=Join-Path $programRoot 'Launcher'
$trackerRoot=Join-Path $programRoot 'Tracker'
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$session=(Get-Process -Id $PID).SessionId
$managedFiles = @('Abrir.cmd','Iniciar.cmd','Remover.cmd','Atualizar.ps1','Compilar.cmd','Version.txt','LEIA-ME.md','src\Contract.cs','src\Catalog.cs','src\AchievementData.cs','src\AchievementView.cs','src\Deck.cs','src\PassiveWindow.cs','src\Launcher.cs','src\VaultWire.cs','src\Screen.cs','src\Art.cs','src\DeckTests.cs','assets\eclipse.png','assets\prints.png','assets\launcher.ico','AEONLauncher.exe','launcher-test.txt')
$generatedFiles = @('AEONLauncher.exe','launcher-test.txt')
function Test-LauncherPlainPath([string]$path) {
 $curr=[IO.Path]::GetFullPath($path)
 while($curr){
  if(Test-Path -LiteralPath $curr){
   $item=Get-Item -LiteralPath $curr -Force
   if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){return $false}
  }
  $parent=[IO.Directory]::GetParent($curr)
  if(!$parent){break}
  $curr=$parent.FullName
 }
 return $true
}
function Read-LauncherMarker([string]$root){
 $file=Join-Path $root 'aeon-install.json'
 if(!(Test-Path -LiteralPath $file -PathType Leaf) -or !(Test-LauncherPlainPath $file)){return $null}
 $item=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
 if($item.Product -ne 'AEON.Launcher' -or !$item.Version -or !$item.Files){return $null}
 [void][version]$item.Version
 return $item
}
function Test-LauncherFile([string]$root,$record){
 $name=[string]$record.Path
 if($managedFiles -notcontains $name){return $false}
 $path=Join-Path $root $name
 if(!(Test-Path -LiteralPath $path -PathType Leaf) -or !(Test-LauncherPlainPath $path)){return $false}
 return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $record.Sha256
}
function Test-LauncherRelease([string]$root,$item){
 if(!$item -or $item.LauncherProtocol -ne 1){return $false}
 foreach($name in @('AEONLauncher.exe','assets\eclipse.png','assets\prints.png')){
  $record=@($item.Files|Where-Object{$_.Path -eq $name})
  if($record.Count -ne 1 -or !(Test-LauncherFile $root $record[0])){return $false}
 }
 return $true
}
function Stop-InstalledLauncher($marker){
 $exe=Join-Path $target 'AEONLauncher.exe'
 foreach($proc in @(Get-Process -Name 'AEONLauncher' -ErrorAction SilentlyContinue)){
  if($proc.SessionId -ne $session -or $proc.HasExited -or $proc.Path -ne $exe){continue}
  $record=@($marker.Files|Where-Object{$_.Path -eq 'AEONLauncher.exe'})
  if($record.Count -ne 1 -or !(Test-LauncherFile $target $record[0])){throw 'Processo sem identidade verificada. Nenhum processo foi encerrado.'}
  try{
   $evt=[Threading.EventWaitHandle]::OpenExisting("Local\AEONLauncherPassiveClose_$sid")
   try{[void]$evt.Set()}finally{$evt.Dispose()}
  }catch{}
  [void]$proc.CloseMainWindow()
  if(!$proc.WaitForExit(6000)){throw 'Feche o seletor de arquivos do Launcher e tente novamente.'}
 }
}
function Remove-LauncherRelease([string]$root,$item){
 if(!$root -or !$item -or !(Test-LauncherPlainPath $root)){return}
 foreach($record in $item.Files){
  if(Test-LauncherFile $root $record){Remove-Item -LiteralPath (Join-Path $root $record.Path) -Force}
 }
 Remove-Item -LiteralPath (Join-Path $root 'aeon-install.json') -Force
 foreach($dir in @((Join-Path $root 'assets'),(Join-Path $root 'src'),$root)){
  if((Test-Path -LiteralPath $dir) -and (Test-LauncherPlainPath $dir) -and @(Get-ChildItem -LiteralPath $dir -Force).Count -eq 0){Remove-Item -LiteralPath $dir}
 }
 if(Test-Path -LiteralPath $root){Write-Host "Arquivos desconhecidos ou modificados preservados em $root."}
}
function Send-LauncherChange {
 try{
  $evt=[Threading.EventWaitHandle]::OpenExisting("Local\AEONLauncherChanged_$sid")
  try{[void]$evt.Set()}finally{$evt.Dispose()}
 }catch{}
}
function Start-LauncherClient {
 $tracker=Join-Path $trackerRoot 'AEONTracker.exe'
 $marker=Join-Path $trackerRoot 'aeon-install.json'
 if((Test-Path -LiteralPath $marker -PathType Leaf) -and (Test-Path -LiteralPath $tracker -PathType Leaf)){
  $installed=Get-Content -LiteralPath $marker -Raw|ConvertFrom-Json
  if($installed.Product -eq 'AEON.Tracker' -and $installed.LauncherProtocol -eq 1){
   Start-Process -FilePath $tracker -ArgumentList '--launcher' -WorkingDirectory $trackerRoot
   return
  }
 }
 Write-Host 'Launcher instalado. Para abrir, instale o Tracker 0.7.2 ou compativel e use Abrir.cmd.'
}
$mutex=[Threading.Mutex]::new($false,"Local\AEONLauncherInstaller_$sid")
$locked=$false
$stage=$null
$backup=$null
$open=$false
try{
 try{$locked=$mutex.WaitOne(3000)}catch [Threading.AbandonedMutexException]{$locked=$true}
 if(!$locked){throw 'Outra atualizacao do Launcher esta em andamento.'}
 if(!(Test-LauncherPlainPath $target)){throw 'A pasta de destino contem um link.'}
 if([string]::Equals($source,$target,[StringComparison]::OrdinalIgnoreCase)){throw 'Use o ZIP extraido fora da pasta de instalacao.'}
 $old=Read-LauncherMarker $target
 if((Test-Path -LiteralPath $target) -and !$old){throw 'Pasta sem marcador do AEON Launcher. Nada foi alterado.'}
 if(!$Remove){
  $version=[version]((Get-Content -LiteralPath (Join-Path $source 'Version.txt') -Raw).Trim())
  if($old -and [version]$old.Version -gt $version){throw 'Ja existe uma versao mais nova do Launcher.'}
  $open=$true
  if(!$old -or ([version]$old.Version -ne $version) -or !(Test-LauncherRelease $target $old)){
   [void](New-Item -ItemType Directory -Path $programRoot -Force)
   $stage=Join-Path $programRoot ('Launcher-stage-'+[Guid]::NewGuid().ToString('N'))
   [void](New-Item -ItemType Directory -Path $stage)
   foreach($name in $managedFiles){
    if($generatedFiles -contains $name){continue}
    $dest=Join-Path $stage $name
    [void](New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force)
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination $dest
   }
   Push-Location $stage
   try{& .\Compilar.cmd; $code=$LASTEXITCODE}finally{Pop-Location}
   if($code -ne 0){throw 'Falha na compilacao ou nos testes. A versao anterior foi mantida.'}
   $records=foreach($name in $managedFiles){
    [pscustomobject]@{Path=$name;Sha256=(Get-FileHash -LiteralPath (Join-Path $stage $name) -Algorithm SHA256).Hash}
   }
   $marker=[pscustomobject]@{Product='AEON.Launcher';LauncherProtocol=1;Version=$version.ToString();Files=$records}
   $marker|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $stage 'aeon-install.json') -Encoding UTF8
   if(!(Test-LauncherRelease $stage (Read-LauncherMarker $stage))){throw 'Falha ao validar arquivos do novo Launcher.'}
  }
 }
 if($Remove -or $stage){
  if($old){
   Stop-InstalledLauncher $old
   $retired=Join-Path $programRoot ('Launcher-retired-'+[Guid]::NewGuid().ToString('N'))
   Move-Item -LiteralPath $target -Destination $retired
   $backup=$retired
  }
  if($stage){
   try{Move-Item -LiteralPath $stage -Destination $target;$stage=$null}catch{
    if($backup -and !(Test-Path -LiteralPath $target)){Move-Item -LiteralPath $backup -Destination $target;$backup=$null}
    throw
   }
  }
  if($backup){try{Remove-LauncherRelease $backup $old}catch{Write-Warning "Arquivos preservados em $backup"}}
 }
 if($Remove){Write-Host 'Launcher removido. Dados, Tracker e Audio preservados.'}
 else{Write-Host "AEON Launcher $version instalado em $target."}
}catch{
 Write-Host "ERRO: $($_.Exception.Message)" -ForegroundColor Red
 exit 1
}finally{
 if($stage -and (Test-Path -LiteralPath $stage) -and (Test-LauncherPlainPath $stage)){
  try{Remove-Item -LiteralPath $stage -Recurse -Force}catch{}
 }
 if($locked){$mutex.ReleaseMutex()}
 $mutex.Dispose()
}
Send-LauncherChange
if($open){Start-LauncherClient}
exit 0
