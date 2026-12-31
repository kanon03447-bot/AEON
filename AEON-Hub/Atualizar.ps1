param([int]$WaitPid=0)
$ErrorActionPreference='Stop'
$source=$PSScriptRoot
$root=Join-Path $env:LOCALAPPDATA 'AEON\Programs'
$target=Join-Path $root 'Hub'
$stage=Join-Path $root ('Hub-stage-'+[guid]::NewGuid().ToString('N'))
$old=Join-Path $root ('Hub-retired-'+[guid]::NewGuid().ToString('N'))
$files=@('Hub.ps1','Atualizar.ps1','Iniciar.cmd','Abrir.cmd','Version.txt','LEIA-ME.md')
function Plain($path){
 for($p=[IO.Path]::GetFullPath($path);$p;){
  if((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){return $false}
  $parent=[IO.Directory]::GetParent($p)
  if(!$parent){break};$p=$parent.FullName
 };return $true
}
$mutex=[Threading.Mutex]::new($false,('Local\AEONHubInstaller_'+[Security.Principal.WindowsIdentity]::GetCurrent().User.Value))
$held=$false
try{
 try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
 if(!$held){throw 'Outra atualizacao do Hub em andamento.'}
 if($WaitPid){$p=Get-Process -Id $WaitPid -ErrorAction SilentlyContinue;if($p -and !$p.WaitForExit(30000)){throw 'Feche o Hub antes de atualizar.'}}
 if(!(Plain $target) -or !(Plain $source) -or $source -eq $target){throw 'Destino ou origem invalida.'}
 $markerPath=Join-Path $target 'aeon-install.json'
 $prev=$null
 if(Test-Path -LiteralPath $target){
  if(!(Test-Path -LiteralPath $markerPath) -or !(Plain $markerPath)){throw 'Pasta Hub nao reconhecida.'}
  $prev=Get-Content -LiteralPath $markerPath -Raw|ConvertFrom-Json
  if($prev.Product -ne 'AEON.Hub'){throw 'Pasta Hub nao reconhecida.'}
 }
 $v=[version]((Get-Content -LiteralPath (Join-Path $source 'Version.txt') -Raw).Trim())
 if($prev -and [version]$prev.Version -gt $v){throw 'Hub instalado e mais novo.'}
 [void](New-Item -ItemType Directory -Path $stage -Force)
 foreach($f in $files){
  Copy-Item -LiteralPath (Join-Path $source $f) -Destination (Join-Path $stage $f)
 }
 $errors=$null;$tokens=$null
 [void][System.Management.Automation.Language.Parser]::ParseFile((Join-Path $stage 'Hub.ps1'),[ref]$tokens,[ref]$errors)
 if($errors){throw 'Sintaxe do Hub invalida.'}
 $records=@(foreach($f in $files){[pscustomobject]@{Path=$f;Sha256=(Get-FileHash -LiteralPath (Join-Path $stage $f)).Hash}})
 [pscustomobject]@{Product='AEON.Hub';Version=$v.ToString();Files=$records}|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $stage 'aeon-install.json') -Encoding UTF8
 if($prev){Move-Item -LiteralPath $target -Destination $old}
 try{Move-Item -LiteralPath $stage -Destination $target}catch{if($prev -and !(Test-Path -LiteralPath $target)){Move-Item -LiteralPath $old -Destination $target};throw}
 if($prev){
  foreach($rec in $prev.Files){if($files -contains $rec.Path){$p=Join-Path $old $rec.Path;if((Plain $p) -and (Test-Path -LiteralPath $p) -and (Get-FileHash -LiteralPath $p).Hash -eq $rec.Sha256){Remove-Item -LiteralPath $p -Force}}}
  Remove-Item -LiteralPath (Join-Path $old 'aeon-install.json') -Force
  if(@(Get-ChildItem -LiteralPath $old -Force).Count -eq 0){Remove-Item -LiteralPath $old}
 }
 $shortcut=Join-Path ([Environment]::GetFolderPath('Programs')) 'AEON Hub.lnk'
 try{
  $w=New-Object -ComObject WScript.Shell;$s=$w.CreateShortcut($shortcut)
  $s.TargetPath=(Join-Path $target 'Abrir.cmd');$s.WorkingDirectory=$target;$s.Description='Gerenciar AEON';$s.Save()
 }catch{}
 Start-Process powershell.exe -ArgumentList @('-NoProfile','-WindowStyle','Hidden','-ExecutionPolicy','Bypass','-File',('"'+(Join-Path $target 'Hub.ps1')+'"')) -WorkingDirectory $root -WindowStyle Hidden
 exit 0
}catch{Write-Host "ERRO: $($_.Exception.Message)" -ForegroundColor Red;exit 1}
finally{if(Test-Path -LiteralPath $stage){if(Plain $stage){Remove-Item -LiteralPath $stage -Recurse -Force}};if($held){$mutex.ReleaseMutex()};$mutex.Dispose()}
