# AEON Library, per-user installation for Windows PowerShell 5.1.
param([switch]$Remove)
$ErrorActionPreference='Stop'
$source=[IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$programRoot=Join-Path $env:LOCALAPPDATA 'AEON\Programs'
$target=Join-Path $programRoot 'Library'
$trackerRoot=Join-Path $programRoot 'Tracker'
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$session=(Get-Process -Id $PID).SessionId
$managedFiles = @('Abrir.cmd','Iniciar.cmd','Remover.cmd','Atualizar.ps1','Compilar.cmd','Version.txt','LEIA-ME.md','src\Core.cs','src\Catalog.cs','src\AchievementData.cs','src\AchievementSync.cs','src\Sync.cs','src\LibraryApp.cs','src\LibraryTests.cs','assets\library.ico','AEONLibrary.exe','library-test.txt')
$generatedFiles = @('AEONLibrary.exe','library-test.txt')
function Test-LibraryPlainPath([string]$path) {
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
function Read-LibraryMarker([string]$root){
 $file=Join-Path $root 'aeon-install.json'
 if(!(Test-Path -LiteralPath $file -PathType Leaf) -or !(Test-LibraryPlainPath $file)){return $null}
 $item=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
 if($item.Product -ne 'AEON.Library' -or !$item.Version -or !$item.Files){return $null}
 [void][version]$item.Version
 return $item
}
function Test-LibraryFile([string]$root,$record){
 $name=[string]$record.Path
 if($managedFiles -notcontains $name){return $false}
 $path=Join-Path $root $name
 if(!(Test-Path -LiteralPath $path -PathType Leaf) -or !(Test-LibraryPlainPath $path)){return $false}
 return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $record.Sha256
}
function Test-LibraryRelease([string]$root,$item){
 if(!$item -or $item.LibraryProtocol -ne 1){return $false}
 foreach($name in @('AEONLibrary.exe','assets\library.ico')){
  $record=@($item.Files|Where-Object{$_.Path -eq $name})
  if($record.Count -ne 1 -or !(Test-LibraryFile $root $record[0])){return $false}
 }
 return $true
}
function Stop-InstalledLibrary($marker){
 $exe=Join-Path $target 'AEONLibrary.exe'
 foreach($proc in @(Get-Process -Name 'AEONLibrary' -ErrorAction SilentlyContinue)){
  if($proc.SessionId -ne $session -or $proc.HasExited -or $proc.Path -ne $exe){continue}
  $record=@($marker.Files|Where-Object{$_.Path -eq 'AEONLibrary.exe'})
  if($record.Count -ne 1 -or !(Test-LibraryFile $target $record[0])){throw 'Processo sem identidade verificada. Nenhum processo foi encerrado.'}
  try{$event=[Threading.EventWaitHandle]::OpenExisting("Local\AEONLibraryStop_$sid");try{[void]$event.Set()}finally{$event.Dispose()}}catch{[void]$proc.CloseMainWindow()}
  if(!$proc.WaitForExit(35000)){throw 'A Library ainda esta concluindo uma operacao. Aguarde e tente novamente.'}
 }
}
function Remove-LibraryRelease([string]$root,$item){
 if(!$root -or !$item -or !(Test-LibraryPlainPath $root)){return}
 foreach($record in $item.Files){
  if(Test-LibraryFile $root $record){Remove-Item -LiteralPath (Join-Path $root $record.Path) -Force}
 }
 Remove-Item -LiteralPath (Join-Path $root 'aeon-install.json') -Force
 foreach($dir in @((Join-Path $root 'assets'),(Join-Path $root 'src'),$root)){
  if((Test-Path -LiteralPath $dir) -and (Test-LibraryPlainPath $dir) -and @(Get-ChildItem -LiteralPath $dir -Force).Count -eq 0){Remove-Item -LiteralPath $dir}
 }
 if(Test-Path -LiteralPath $root){Write-Host "Arquivos desconhecidos ou modificados preservados em $root."}
}
$mutex=[Threading.Mutex]::new($false,"Local\AEONLibraryInstaller_$sid")
$locked=$false
$stage=$null
$backup=$null
$open=$false
try{
 try{$locked=$mutex.WaitOne(3000)}catch [Threading.AbandonedMutexException]{$locked=$true}
 if(!$locked){throw 'Outra atualizacao do Library esta em andamento.'}
 if(!(Test-LibraryPlainPath $target)){throw 'A pasta de destino contem um link.'}
 if([string]::Equals($source,$target,[StringComparison]::OrdinalIgnoreCase)){throw 'Use o ZIP extraido fora da pasta de instalacao.'}
 $old=Read-LibraryMarker $target
 if((Test-Path -LiteralPath $target) -and !$old){throw 'Pasta sem marcador do AEON Library. Nada foi alterado.'}
 if(!$Remove){
  $version=[version]((Get-Content -LiteralPath (Join-Path $source 'Version.txt') -Raw).Trim())
  if($old -and [version]$old.Version -gt $version){throw 'Ja existe uma versao mais nova do Library.'}
  $open=$true
  if(!$old -or ([version]$old.Version -ne $version) -or !(Test-LibraryRelease $target $old)){
   [void](New-Item -ItemType Directory -Path $programRoot -Force)
   $stage=Join-Path $programRoot ('Library-stage-'+[Guid]::NewGuid().ToString('N'))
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
   $marker=[pscustomobject]@{Product='AEON.Library';LibraryProtocol=1;Version=$version.ToString();Files=$records}
   $marker|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $stage 'aeon-install.json') -Encoding UTF8
   if(!(Test-LibraryRelease $stage (Read-LibraryMarker $stage))){throw 'Falha ao validar arquivos do novo Library.'}
  }
 }
 if($Remove -or $stage){
  if($old){
   Stop-InstalledLibrary $old
   $retired=Join-Path $programRoot ('Library-retired-'+[Guid]::NewGuid().ToString('N'))
   Move-Item -LiteralPath $target -Destination $retired
   $backup=$retired
  }
  if($stage){
   try{Move-Item -LiteralPath $stage -Destination $target;$stage=$null}catch{
    if($backup -and !(Test-Path -LiteralPath $target)){Move-Item -LiteralPath $backup -Destination $target;$backup=$null}
    throw
   }
  }
  if($backup){try{Remove-LibraryRelease $backup $old}catch{Write-Warning "Arquivos preservados em $backup"}}
 }
 if($Remove){Write-Host 'Library removido. Catalogo, cache e demais modulos preservados.'}
 else{Write-Host "AEON Library $version instalado em $target."}
}catch{
 Write-Host "ERRO: $($_.Exception.Message)" -ForegroundColor Red
 exit 1
}finally{
 if($stage -and (Test-Path -LiteralPath $stage) -and (Test-LibraryPlainPath $stage)){
  try{Remove-Item -LiteralPath $stage -Recurse -Force}catch{}
 }
 if($locked){$mutex.ReleaseMutex()}
 $mutex.Dispose()
}
if($open){Start-Process -FilePath (Join-Path $target 'AEONLibrary.exe') -WorkingDirectory $target}
exit 0
