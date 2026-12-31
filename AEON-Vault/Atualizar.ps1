# AEON Vault, per-user installation for Windows PowerShell 5.1.
param([switch]$Remove)
$ErrorActionPreference='Stop'
$source=[IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
$programRoot=Join-Path $env:LOCALAPPDATA 'AEON\Programs'
$target=Join-Path $programRoot 'Vault'
$trackerRoot=Join-Path $programRoot 'Tracker'
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$session=(Get-Process -Id $PID).SessionId
$managedFiles = @('Iniciar.cmd','Remover.cmd','Abrir.cmd','Atualizar.ps1','Compilar.cmd','Version.txt','LEIA-ME.md','src\VaultWire.cs','src\Discovery.cs','src\Engine.cs','src\Input.cs','src\App.cs','src\VaultTests.cs','assets\vault.ico','assets\save-rules.jsonl','assets\MANIFEST-LICENSE.txt','AEONVault.exe','vault-test.txt')
$generatedFiles = @('AEONVault.exe','vault-test.txt')
function Test-VaultPlainPath([string]$path) {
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
function Read-VaultMarker([string]$root){
 $file=Join-Path $root 'aeon-install.json'
 if(!(Test-Path -LiteralPath $file -PathType Leaf) -or !(Test-VaultPlainPath $file)){return $null}
 $item=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
 if($item.Product -ne 'AEON.Vault' -or !$item.Version -or !$item.Files){return $null}
 [void][version]$item.Version
 return $item
}
function Test-VaultFile([string]$root,$record){
 $name=[string]$record.Path
 if($managedFiles -notcontains $name){return $false}
 $path=Join-Path $root $name
 if(!(Test-Path -LiteralPath $path -PathType Leaf) -or !(Test-VaultPlainPath $path)){return $false}
 return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $record.Sha256
}
function Test-VaultRelease([string]$root,$item){
 if(!$item -or $item.VaultProtocol -ne 1){return $false}
 foreach($name in @('AEONVault.exe','assets\vault.ico','assets\save-rules.jsonl')){
  $record=@($item.Files|Where-Object{$_.Path -eq $name})
  if($record.Count -ne 1 -or !(Test-VaultFile $root $record[0])){return $false}
 }
 return $true
}
function Stop-InstalledVault($marker){
 $exe=Join-Path $target 'AEONVault.exe'
 foreach($proc in @(Get-Process -Name 'AEONVault' -ErrorAction SilentlyContinue)){
  if($proc.SessionId -ne $session -or $proc.HasExited -or $proc.Path -ne $exe){continue}
  $record=@($marker.Files|Where-Object{$_.Path -eq 'AEONVault.exe'})
  if($record.Count -ne 1 -or !(Test-VaultFile $target $record[0])){throw 'Processo sem identidade verificada. Nenhum processo foi encerrado.'}
  [void]$proc.CloseMainWindow()
  if(!$proc.WaitForExit(30000)){throw 'Aguarde o backup atual ou feche a janela do Vault. Nenhum processo foi terminado a forca.'}
 }
}
function Remove-VaultRelease([string]$root,$item){
 if(!$root -or !$item -or !(Test-VaultPlainPath $root)){return}
 foreach($record in $item.Files){
  if(Test-VaultFile $root $record){Remove-Item -LiteralPath (Join-Path $root $record.Path) -Force}
 }
 Remove-Item -LiteralPath (Join-Path $root 'aeon-install.json') -Force
 foreach($dir in @((Join-Path $root 'assets'),(Join-Path $root 'src'),$root)){
  if((Test-Path -LiteralPath $dir) -and (Test-VaultPlainPath $dir) -and @(Get-ChildItem -LiteralPath $dir -Force).Count -eq 0){Remove-Item -LiteralPath $dir}
 }
 if(Test-Path -LiteralPath $root){Write-Host "Arquivos desconhecidos ou modificados preservados em $root."}
}
function Send-VaultChange {
 try{
  $evt=[Threading.EventWaitHandle]::OpenExisting("Local\AEONLauncherChanged_$sid")
  try{[void]$evt.Set()}finally{$evt.Dispose()}
 }catch{}
}
$mutex=[Threading.Mutex]::new($false,"Local\AEONVaultInstaller_$sid")
$locked=$false
$stage=$null
$backup=$null
try{
 try{$locked=$mutex.WaitOne(3000)}catch [Threading.AbandonedMutexException]{$locked=$true}
 if(!$locked){throw 'Outra atualizacao do Vault esta em andamento.'}
 if(!(Test-VaultPlainPath $target)){throw 'A pasta de destino contem um link.'}
 if([string]::Equals($source,$target,[StringComparison]::OrdinalIgnoreCase)){throw 'Use o ZIP extraido fora da pasta de instalacao.'}
 $old=Read-VaultMarker $target
 if((Test-Path -LiteralPath $target) -and !$old){throw 'Pasta sem marcador do AEON Vault. Nada foi alterado.'}
 if(!$Remove){
  $version=[version]((Get-Content -LiteralPath (Join-Path $source 'Version.txt') -Raw).Trim())
  if($old -and [version]$old.Version -gt $version){throw 'Ja existe uma versao mais nova do Vault.'}
  if(!$old -or ([version]$old.Version -ne $version) -or !(Test-VaultRelease $target $old)){
   [void](New-Item -ItemType Directory -Path $programRoot -Force)
   $stage=Join-Path $programRoot ('Vault-stage-'+[Guid]::NewGuid().ToString('N'))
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
   $marker=[pscustomobject]@{Product='AEON.Vault';VaultProtocol=1;Version=$version.ToString();Files=$records}
   $marker|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $stage 'aeon-install.json') -Encoding UTF8
   if(!(Test-VaultRelease $stage (Read-VaultMarker $stage))){throw 'Falha ao validar arquivos do novo Vault.'}
  }
 }
 if($Remove -or $stage){
  if($old){
   Stop-InstalledVault $old
   $retired=Join-Path $programRoot ('Vault-retired-'+[Guid]::NewGuid().ToString('N'))
   Move-Item -LiteralPath $target -Destination $retired
   $backup=$retired
  }
  if($stage){
   try{Move-Item -LiteralPath $stage -Destination $target;$stage=$null}catch{
    if($backup -and !(Test-Path -LiteralPath $target)){Move-Item -LiteralPath $backup -Destination $target;$backup=$null}
    throw
   }
  }
  if($backup){try{Remove-VaultRelease $backup $old}catch{Write-Warning "Arquivos preservados em $backup"}}
 }
 if($Remove){Write-Host 'Vault removido. Todos os backups e perfis foram preservados em AEON\Vault.'}
 else{Write-Host "AEON Vault $version instalado em $target."}
}catch{
 Write-Host "ERRO: $($_.Exception.Message)" -ForegroundColor Red
 exit 1
}finally{
 if($stage -and (Test-Path -LiteralPath $stage) -and (Test-VaultPlainPath $stage)){
  try{Remove-Item -LiteralPath $stage -Recurse -Force}catch{}
 }
 if($locked){$mutex.ReleaseMutex()}
 $mutex.Dispose()
}
exit 0
