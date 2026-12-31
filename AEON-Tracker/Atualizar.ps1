# AEON Tracker: local, on-demand installer. Never removes the data folder.
# Compatible with Windows PowerShell 5.1.
$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$programRoot = Join-Path $env:LOCALAPPDATA 'AEON\Programs'
$target = Join-Path $programRoot 'Tracker'
$data = Join-Path $env:LOCALAPPDATA 'AEON\Tracker'
$startupKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$version = [version]((Get-Content -LiteralPath (Join-Path $source 'Version.txt') -Raw).Trim())
$legacy = (Get-Content -LiteralPath (Join-Path $source 'legacy-releases.json') -Raw | ConvertFrom-Json)
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$session = (Get-Process -Id $PID).SessionId
$managedFiles = @('Atualizar.ps1','Compilar.cmd','Diagnostico.cmd','Iniciar.cmd','LEIA-ME.md','Painel.cmd','Testar.cmd','Version.txt','assets\monitor.ico','assets\tracker.ico','legacy-releases.json','src\App.cs','src\Appearance.cs','src\ApplicationLedger.cs','src\ConsoleHost.cs','src\VaultWire.cs','src\VaultDispatch.cs','src\Core.cs','src\Catalog.cs','src\Dashboard.cs','src\Deck.cs','src\OverlayContract.cs','src\PassiveWindow.cs','src\Ledger.cs','src\Modules.cs','src\Return.cs','src\SelfTest.cs','src\Windows.cs','AEONTracker.exe','AEONMonitor.exe','self-test.txt','monitor-test.txt')
$generatedFiles = @('AEONTracker.exe','AEONMonitor.exe','self-test.txt','monitor-test.txt')
$bundledFiles = @('src\DisplayCompatibility.cs','src\Launcher.cs','src\Art.cs','src\Screen.cs','src\DeckTests.cs','assets\eclipse.png','assets\prints.png','Abrir.cmd','AEONLauncher.exe','launcher-test.txt')
# Canonical paths only; never traverse a junction/symlink while cleaning.
function Same-Path([string]$a,[string]$b) {
 if(!$a -or !$b){return $false}
 return [string]::Equals([IO.Path]::GetFullPath($a).TrimEnd('\'),[IO.Path]::GetFullPath($b).TrimEnd('\'),[StringComparison]::OrdinalIgnoreCase)
}
function Is-PlainPath([string]$path) {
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
function File-Matches([string]$root,$record) {
 $rel=[string]$record.Path
 if(($managedFiles -notcontains $rel) -and ($bundledFiles -notcontains $rel)){return $false}
 $path=Join-Path $root $rel
 if(!(Test-Path -LiteralPath $path -PathType Leaf) -or !(Is-PlainPath $path)){return $false}
 return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq [string]$record.Sha256
}
function Read-Marker([string]$root) {
 $path=Join-Path $root 'aeon-install.json'
 if(!(Test-Path -LiteralPath $path -PathType Leaf) -or !(Is-PlainPath $path)){return $null}
 try {
  $m=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
  if($m.Product -ne 'AEON.Tracker' -or !$m.Version -or !$m.Files){return $null}
  [void][version]$m.Version
  return $m
 }catch{return $null}
}
function Marker-Valid([string]$root,$marker) {
 if(!$marker){return $false}
 $names=@('AEONTracker.exe','AEONMonitor.exe')
 if([version]$marker.Version -eq [version]'0.7.0'){$names+=@('AEONLauncher.exe','assets\eclipse.png','assets\prints.png')}
 foreach($name in $names){
  $record=@($marker.Files|Where-Object{$_.Path -eq $name})
  if($record.Count -ne 1 -or !(File-Matches $root $record[0])){return $false}
 }
 return $true
}
function Legacy-Release([string]$root) {
 if(!(Test-Path -LiteralPath $root -PathType Container) -or !(Is-PlainPath $root)){return $null}
 foreach($release in $legacy){
  $app=@($release.Files|Where-Object{$_.Path -eq 'src\App.cs'})
  $core=@($release.Files|Where-Object{$_.Path -eq 'src\Core.cs','src\Catalog.cs'})
  if($app.Count -eq 1 -and $core.Count -eq 1 -and (File-Matches $root $app[0]) -and (File-Matches $root $core[0])){return $release}
 }
 return $null
}
function Is-OurFolder([string]$root) {
 if(!$root -or !(Is-PlainPath $root)){return $false}
 if(Same-Path $root $source){return $true} # current extracted package
 if(Marker-Valid $root (Read-Marker $root)){return $true}
 return $null -ne (Legacy-Release $root)
}
function Get-AeonProcesses {
 return @(Get-Process -Name 'AEONTracker','AEONMonitor','AEONLauncher' -ErrorAction SilentlyContinue|Where-Object{
  $_.SessionId -eq $session -and !$_.HasExited -and
   ($_.ProcessName -ne 'AEONLauncher' -or ($_.Path -and (Same-Path $_.Path (Join-Path $target 'AEONLauncher.exe'))))
 })
}
function Launch-Installed {
 Start-Process -FilePath (Join-Path $target 'AEONTracker.exe') -ArgumentList '--quiet'
 Start-Process -FilePath (Join-Path $target 'AEONMonitor.exe')
}
function Read-State {
 $path=Join-Path $data 'state.json'
 if(!(Test-Path -LiteralPath $path -PathType Leaf)){return $null}
 # Read with delete-share so an atomic checkpoint is never blocked by the installer.
 $stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
 try {
  $reader=[IO.StreamReader]::new($stream)
  try{return ($reader.ReadToEnd()|ConvertFrom-Json)}finally{$reader.Dispose()}
 }finally{$stream.Dispose()}
}
function Wait-LegacyIdle($process) {
 # Old releases have no graceful external stop. Never kill while tracking games.
 $stable=0
 $stale=0
 Write-Host 'Aguardando uma janela segura para substituir a versao antiga...'
 while(!$process.HasExited){
  $snapshot=$null
  try{$snapshot=Read-State}catch{}
  $fresh=$false
  if($snapshot -and $snapshot.TrackerOnline -and $snapshot.UpdatedUtc){
   try {
    $age=([DateTime]::UtcNow-([DateTime]::Parse([string]$snapshot.UpdatedUtc).ToUniversalTime())).TotalSeconds
    $fresh=$age -ge -5 -and $age -le 30
   }catch{}
  }
  if($fresh){$stale=0}else{$stale++}
  if($stale -ge 60){throw 'A versao antiga nao esta atualizando o estado. Encerre-a pela bandeja; nenhum jogo sera interrompido a forca.'}
  if($fresh -and $null -ne $snapshot.Games -and @($snapshot.Games).Count -eq 0){
   $stable++
   if($stable -ge 3){return}
  }else{$stable=0}
  Start-Sleep -Seconds 1
 }
}
function Close-AeonProcess($process) {
 if($process.HasExited){return}
 if($process.ProcessName -eq 'AEONLauncher'){
  [void]$process.CloseMainWindow()
  if(!$process.WaitForExit(5000)){throw 'Termine a escolha de arquivos do Launcher e tente novamente.'}
 }elseif($process.ProcessName -eq 'AEONMonitor'){
  [void]$process.CloseMainWindow()
  if(!$process.WaitForExit(4000)){if(!$process.HasExited){$process.Kill()};[void]$process.WaitForExit(5000)}
 }else{
  # v0.3+ replies to a same-user local named event and flushes its log on shutdown.
  $evt=$null
  try{$evt=[Threading.EventWaitHandle]::OpenExisting("Local\AEONTrackerStop_$sid")}catch{}
  if($evt){
   try{[void]$evt.Set();if(!$process.WaitForExit(12000)){throw 'O Tracker nao confirmou encerramento seguro. Tente novamente.'}}finally{$evt.Dispose()}
  }else{
   Wait-LegacyIdle $process
   if(!$process.HasExited){$process.Kill();if(!$process.WaitForExit(6000)){throw 'O Tracker antigo nao encerrou.'}}
  }
 }
 if(!$process.HasExited){throw "Processo ainda ativo: $($process.Id)"}
}
function Remove-VerifiedRelease([string]$root,$release,[bool]$installed) {
 # No recursive deletion. Remove exact-hash package files; explicitly known generated outputs only in legacy folders.
 if(!$release -or !$root -or !(Is-PlainPath $root) -or (Same-Path $root $source) -or (Same-Path $root $target) -or (Same-Path $root $data)){return}
 foreach($record in @($release.Files)){
  if(File-Matches $root $record){try{Remove-Item -LiteralPath (Join-Path $root $record.Path) -Force}catch{Write-Warning "Arquivo preservado: $($record.Path)"}}
 }
 if(!$installed){
  $outputs=$generatedFiles
  if($release.Version -eq '0.7.0'){$outputs+=@('AEONLauncher.exe','launcher-test.txt')}
  foreach($name in $outputs){
   $path=Join-Path $root $name
   if((Test-Path -LiteralPath $path -PathType Leaf) -and (Is-PlainPath $path)){try{Remove-Item -LiteralPath $path -Force}catch{Write-Warning "Arquivo preservado: $name"}}
  }
 }else{
  $markerPath=Join-Path $root 'aeon-install.json'
  if(Test-Path -LiteralPath $markerPath -PathType Leaf){try{Remove-Item -LiteralPath $markerPath -Force}catch{}}
 }
 # Remove directories only if empty, never touch other user files.
 foreach($dir in @((Join-Path $root 'src'),(Join-Path $root 'assets'),$root)){
  if((Test-Path -LiteralPath $dir -PathType Container) -and (Is-PlainPath $dir) -and @(Get-ChildItem -LiteralPath $dir -Force).Count -eq 0){try{Remove-Item -LiteralPath $dir}catch{}}
 }
}
$mutex=[Threading.Mutex]::new($false,"Local\AEONTrackerInstaller_$sid")
$locked=$false
$stage=$null
$backup=$null
$swapped=$false
$previouslyRunning=@()
try {
 try{$locked=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$locked=$true}
 if(!$locked){throw 'Ja existe uma atualizacao do AEON em andamento.'}
 if(!(Is-PlainPath $programRoot)){throw 'Pasta de programas contem um link. Nenhum arquivo foi alterado.'}
 [void](New-Item -ItemType Directory -Path $programRoot -Force)
 $oldMarker=Read-Marker $target
 if(Test-Path -LiteralPath $target){
  if(!$oldMarker){throw "Pasta de destino existente sem marcador AEON: $target. Nada foi substituido."}
  if(([version]$oldMarker.Version -ge $version) -and (Marker-Valid $target $oldMarker)){
   Write-Host "AEON $($oldMarker.Version) ja instalado."
   $legacyRunning=@()
   foreach($running in @(Get-AeonProcesses)){
    if(!$running.Path){throw 'Nao foi possivel verificar um processo AEON existente.'}
    $runningRoot=Split-Path -Parent $running.Path
    if(!(Same-Path $runningRoot $target)){
     if(!(Is-OurFolder $runningRoot)){throw "Instancia nao reconhecida: $runningRoot."}
     $legacyRunning+=,$running
    }
   }
   foreach($running in @($legacyRunning|Where-Object{$_.ProcessName -in @('AEONLauncher','AEONMonitor')})){Close-AeonProcess $running}
   foreach($running in @($legacyRunning|Where-Object{$_.ProcessName -eq 'AEONTracker'})){Close-AeonProcess $running}
   $runValue=$null
   try{$runValue=(Get-ItemProperty -LiteralPath $startupKey -Name AEONTracker -ErrorAction Stop).AEONTracker}catch{}
   if($runValue){try{Set-ItemProperty -LiteralPath $startupKey -Name AEONTracker -Value ('"'+(Join-Path $target 'AEONTracker.exe')+'"')}catch{Write-Warning 'Reconfigure a inicializacao automatica pela bandeja.'}}
   Launch-Installed
   exit 0
  }
  if([version]$oldMarker.Version -gt $version){throw 'Pacote mais antigo que a instalacao atual. Downgrade bloqueado.'}
 }
 # Discover only running AEON instances and its explicit Startup entry; do not scan drives.
 $oldFolders=@{}
 $processes=Get-AeonProcesses
 foreach($proc in $processes){
  if(!$proc.Path){throw 'Nao foi possivel verificar a identidade de um processo AEON. Feche-o pela bandeja e tente novamente.'}
  $root=Split-Path -Parent $proc.Path
  if(!(Is-OurFolder $root)){throw "Instancia nao reconhecida: $root. Nenhum processo sera encerrado."}
  $oldFolders[$root]=Legacy-Release $root
  $previouslyRunning+=,[pscustomobject]@{Path=$proc.Path; Name=$proc.ProcessName}
 }
 $startup=$null
 try{$startup=(Get-ItemProperty -LiteralPath $startupKey -Name AEONTracker -ErrorAction Stop).AEONTracker}catch{}
 if($startup){
  $oldExe=$null
  if($startup -match '^"([^"]+)"'){$oldExe=$Matches[1]}elseif($startup -match '^(.+?AEONTracker\.exe)(?:\s|$)'){$oldExe=$Matches[1]}
  if($oldExe -and [IO.Path]::IsPathRooted($oldExe)){
   $root=Split-Path -Parent $oldExe
   if(Is-OurFolder $root){$oldFolders[$root]=Legacy-Release $root}
  }
 }
 # Compile and self-test in a fresh, owned stage before disturbing the running installation.
 $newStage=Join-Path $programRoot ('Tracker-stage-'+[Guid]::NewGuid().ToString('N'))
 [void](New-Item -ItemType Directory -Path $newStage)
 $stage=$newStage
 foreach($name in $managedFiles){
  if($generatedFiles -contains $name){continue}
  $in=Join-Path $source $name
  if(!(Test-Path -LiteralPath $in -PathType Leaf)){throw "Arquivo ausente no pacote: $name"}
  $out=Join-Path $stage $name
  [void](New-Item -ItemType Directory -Path (Split-Path -Parent $out) -Force)
  Copy-Item -LiteralPath $in -Destination $out
 }
 Push-Location $stage
 try{& .\Compilar.cmd; $buildExit=$LASTEXITCODE}finally{Pop-Location}
 if($buildExit -ne 0){throw 'Compilacao ou autotestes falharam. Instalacao anterior preservada.'}
 $records=@()
 foreach($name in $managedFiles){
  $path=Join-Path $stage $name
  if(Test-Path -LiteralPath $path -PathType Leaf){$records+=@([pscustomobject]@{Path=$name;Sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash})}
 }
 $marker=[pscustomobject]@{Product='AEON.Tracker';LauncherProtocol=1;Version=$version.ToString();Files=$records}
 $marker|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $stage 'aeon-install.json') -Encoding UTF8
 if(!(Marker-Valid $stage $marker)){throw 'Binarios compilados nao puderam ser verificados.'}
 # Recheck processes, including any started during compilation.
 $processes=Get-AeonProcesses
 foreach($proc in $processes){
  if(!$proc.Path -or !(Is-OurFolder (Split-Path -Parent $proc.Path))){throw 'Instancia nao reconhecida iniciada durante compilacao. Atualizacao cancelada.'}
  $root=Split-Path -Parent $proc.Path
  $oldFolders[$root]=Legacy-Release $root
 }
 foreach($proc in @($processes|Where-Object{$_.ProcessName -in @('AEONLauncher','AEONMonitor')})){Close-AeonProcess $proc}
 foreach($proc in @($processes|Where-Object{$_.ProcessName -eq 'AEONTracker'})){Close-AeonProcess $proc}
 if(@(Get-AeonProcesses).Count -ne 0){throw 'Um processo AEON ainda esta em execucao; instalacao anterior mantida.'}
 # Transactional swap on the same disk. Data folder is not part of the swap.
 if(Test-Path -LiteralPath $target){
  $backup=Join-Path $programRoot ('Tracker-retired-'+[Guid]::NewGuid().ToString('N'))
  Move-Item -LiteralPath $target -Destination $backup
 }
 try{Move-Item -LiteralPath $stage -Destination $target;$stage=$null;$swapped=$true}catch{
  if($backup -and !(Test-Path -LiteralPath $target)){Move-Item -LiteralPath $backup -Destination $target;$backup=$null}
  throw
 }
 if($startup){
  try{Set-ItemProperty -LiteralPath $startupKey -Name AEONTracker -Value ('"'+(Join-Path $target 'AEONTracker.exe')+'"')}catch{Write-Warning 'Nao foi possivel atualizar a inicializacao automatica. Reconfigure pela bandeja.'}
 }
 Launch-Installed
 # Cleanup only after successful compilation, swap and launch.
 if($backup -and $oldMarker){Remove-VerifiedRelease $backup $oldMarker $true}
 foreach($root in @($oldFolders.Keys)){
  if($oldFolders[$root]){Remove-VerifiedRelease $root $oldFolders[$root] $false}
 }
 Write-Host "AEON Tracker $version instalado em $target."
 Write-Host "Historico e configuracoes preservados em $data."
 exit 0
}catch{
 Write-Host "ERRO: $($_.Exception.Message)" -ForegroundColor Red
 if($backup -and !(Test-Path -LiteralPath $target) -and (Test-Path -LiteralPath $backup)){try{Move-Item -LiteralPath $backup -Destination $target;$backup=$null}catch{}}
 # If old runtime was stopped but no replacement started, attempt to restore that session.
 if(!$swapped -and @(Get-AeonProcesses).Count -eq 0){
  foreach($old in @($previouslyRunning|Where-Object{$_.Name -eq 'AEONTracker'})){
   if(Test-Path -LiteralPath $old.Path -PathType Leaf){try{Start-Process -FilePath $old.Path -ArgumentList '--quiet'}catch{};break}
  }
 }
 exit 1
}finally{
 if($stage -and (Test-Path -LiteralPath $stage) -and (Is-PlainPath $stage)){
  # Stage name is generated by us; retain only the build diagnostics if removal fails.
  try{Remove-Item -LiteralPath $stage -Recurse -Force}catch{}
 }
 if($locked){$mutex.ReleaseMutex()}
 $mutex.Dispose()
}
