param(
 [ValidateSet('UI','Refresh','Install','Remove','Verify')][string]$Mode='UI',
 [string]$Ids='',
 [int]$WaitPid=0,
 [switch]$SelfTest
)
$ErrorActionPreference='Stop'
try{[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false);$OutputEncoding=[Console]::OutputEncoding}catch{}
$root=Join-Path $env:LOCALAPPDATA 'AEON'
$programs=Join-Path $root 'Programs'
$hubData=Join-Path $root 'Hub'
$cache=Join-Path $hubData 'catalog.json'
$script:hubScript=$PSCommandPath
$repo='kanon03447-bot/AEON'
$raw="https://raw.githubusercontent.com/$repo/main"
$release="https://github.com/$repo/releases"
$names=[ordered]@{Tracker='Deteccao e orquestracao';Audio='Automacao do Opera GX';Launcher='Interface de jogos';Library='Catalogo e conquistas';Vault='Saves e perfis';Hub='Gerenciador de modulos'}
$exeNames=@{Tracker='AEONTracker';Audio='AEONAudio';Launcher='AEONLauncher';Library='AEONLibrary';Vault='AEONVault'}
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
function Plain([string]$path){
 for($p=[IO.Path]::GetFullPath($path);$p;){
  if((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){return $false}
  $parent=[IO.Directory]::GetParent($p);if(!$parent){break};$p=$parent.FullName
 };return $true
}
function SafeRel([string]$p){
 if(!$p -or $p.Length -gt 240 -or $p -notmatch '^[A-Za-z0-9_. /-]+$' -or $p.StartsWith('/') -or $p.Contains('//')){return $false}
 foreach($part in $p.Split('/')){if($part -in @('.','..') -or $part.TrimEnd(' ','.') -ne $part -or $part -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)'){return $false}}
 return $true
}
function Get-Installed([string]$id){
 $folder=Join-Path $programs $id
 if(!(Plain $folder)){return $null}
 try {
  if($id -eq 'Audio'){
   $f=Join-Path $folder 'aeon-audio-install.txt';$e=Join-Path $folder 'AEONAudio.exe'
   if((Plain $f) -and (Plain $e) -and (Test-Path -LiteralPath $e) -and (Test-Path -LiteralPath $f)){
    $s=(Get-Content -LiteralPath $f -Raw).Trim()
    if($s -match '^AEON Audio (\d+\.\d+\.\d+)$' -and [Diagnostics.FileVersionInfo]::GetVersionInfo($e).ProductName -eq 'AEON Audio'){return $Matches[1]}
   };return $null
  }
  $f=Join-Path $folder 'aeon-install.json'
  if(!(Plain $f) -or !(Test-Path -LiteralPath $f)){return $null}
  $m=Get-Content -LiteralPath $f -Raw|ConvertFrom-Json
  if($m.Product -eq "AEON.$id" -and $m.Version -match '^\d+\.\d+\.\d+$'){return [string]$m.Version}
 }catch{}
 return $null
}
function Validate-Catalog($c){
 if(!$c -or $c.Schema -ne 1 -or !$c.Modules -or @($c.Modules).Count -ne $names.Count){throw 'Catalogo AEON invalido.'}
 if($c.Tag -and $c.Tag -notmatch '^aeon-[0-9a-f]{40}$'){throw 'Tag de release invalida.'}
 $seen=@{}
 foreach($m in $c.Modules){
  if(!$names.Contains([string]$m.Id) -or $seen[$m.Id] -or [string]$m.Version -notmatch '^\d+\.\d+\.\d+$' -or !$m.Files -or @($m.Files).Count -gt 250){throw 'Modulo invalido no catalogo.'}
  $seen[$m.Id]=$true;$local=@{};$sum=0L
  foreach($f in $m.Files){
   if(!(SafeRel $f.Path) -or $local[$f.Path] -or $f.Sha256 -notmatch '^[0-9a-fA-F]{64}$' -or $f.Bytes -lt 1 -or $f.Bytes -gt 32MB){throw 'Arquivo invalido no catalogo.'}
   $local[$f.Path]=$true;$sum+=[long]$f.Bytes
  }
  if($sum -gt 128MB -or !$local['Atualizar.ps1'] -or !$local['Version.txt']){throw 'Pacote incompleto ou grande demais.'}
  if($c.Tag -and ($m.Package -ne "AEON-$($m.Id)-v$($m.Version).zip" -or $m.PackageSha256 -notmatch '^[0-9a-fA-F]{64}$' -or $m.PackageBytes -lt 1 -or $m.PackageBytes -gt 128MB)){throw 'Release invalida.'}
 }
 return $c
}
function Read-Catalog{
 if(!(Plain $cache) -or !(Test-Path -LiteralPath $cache)){return $null}
 if((Get-Item -LiteralPath $cache).Length -gt 2MB){throw 'Catalogo grande demais.'}
 return (Validate-Catalog (Get-Content -LiteralPath $cache -Raw|ConvertFrom-Json))
}
function Fetch([string]$url,[string]$path,[long]$limit){
 if(!(Plain $path)){throw 'Caminho de download invalido.'}
 $request=[Net.HttpWebRequest]::Create($url)
 $request.UserAgent='AEON-Hub/0.1.2';$request.Timeout=30000;$request.ReadWriteTimeout=30000;$request.MaximumAutomaticRedirections=5
 $response=$request.GetResponse()
 try{
  if($response.ResponseUri.Scheme -ne 'https' -or $response.ContentLength -gt $limit){throw 'Download invalido.'}
  $src=$response.GetResponseStream();$dst=[IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
  try{$buf=New-Object byte[] 65536;$total=0L;while(($n=$src.Read($buf,0,$buf.Length)) -gt 0){$total+=$n;if($total -gt $limit){throw 'Download excede o limite.'};$dst.Write($buf,0,$n)}}finally{$dst.Dispose();$src.Dispose()}
 }finally{$response.Dispose()}
}
function Commit-Catalog([string]$tmp,[string]$dest){
 if(!(Plain $tmp) -or !(Plain $dest)){throw 'Caminho de catalogo invalido.'}
 if(Test-Path -LiteralPath $dest){
  $backup=Join-Path (Split-Path -Parent $dest) ('catalog-backup-'+[guid]::NewGuid().ToString('N')+'.tmp')
  # Windows PowerShell 5.1 marshals a null string as an empty backup path.
  # Pass a real path to the atomic File.Replace overload.
  [IO.File]::Replace($tmp,$dest,$backup)
  try{if(Test-Path -LiteralPath $backup){Remove-Item -LiteralPath $backup -Force}}catch{}
 }else{[IO.File]::Move($tmp,$dest)}
}
function Refresh-Catalog{
 if(!(Plain $hubData) -or !(Plain $cache)){throw 'Pasta Hub invalida.'}
 [void](New-Item -ItemType Directory -Path $hubData -Force)
 $tmp=Join-Path $hubData ('catalog-'+[guid]::NewGuid().ToString('N')+'.tmp')
 try{
  try{Fetch "$release/latest/download/aeon-catalog.json" $tmp 2MB}
  catch {if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Force};Fetch "$raw/catalog.json" $tmp 2MB}
  $c=Validate-Catalog (Get-Content -LiteralPath $tmp -Raw|ConvertFrom-Json)
  Commit-Catalog $tmp $cache
  return $c
 }finally{if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Force}}
}
function Check-File([string]$file,$rec){
 if(!(Plain $file) -or !(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -ne [long]$rec.Bytes -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $rec.Sha256){throw "Arquivo divergente: $($rec.Path)"}
}
function Prepare($c,$m,[string]$work){
 $dest=Join-Path $work ("AEON-"+$m.Id);[void](New-Item -ItemType Directory -Path $dest)
 if($c.Tag){
  $zipFile=Join-Path $work $m.Package
  Fetch "$release/download/$($c.Tag)/$($m.Package)" $zipFile ([long]$m.PackageBytes)
  Check-File $zipFile ([pscustomobject]@{Path=$m.Package;Bytes=$m.PackageBytes;Sha256=$m.PackageSha256})
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $zip=[IO.Compression.ZipFile]::OpenRead($zipFile)
  try{
   $expected=@{};foreach($rec in $m.Files){$expected["AEON-$($m.Id)/$($rec.Path)"]=$rec}
   $seen=@{}
   foreach($entry in $zip.Entries){
    if(!$entry.Name){continue}
    $rec=$expected[$entry.FullName]
    if(!$rec -or $seen[$entry.FullName] -or $entry.Length -ne [long]$rec.Bytes -or ($entry.ExternalAttributes -band 0xF0000000) -eq 0xA0000000){throw 'Entrada ZIP invalida.'}
    $seen[$entry.FullName]=$true;$file=Join-Path $dest $rec.Path
    [void](New-Item -ItemType Directory -Path (Split-Path -Parent $file) -Force)
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$file,$false)
    Check-File $file $rec
   }
   if($seen.Count -ne $expected.Count){throw 'ZIP incompleto.'}
  }finally{$zip.Dispose()}
 }else{
  foreach($rec in $m.Files){
   $file=Join-Path $dest $rec.Path
   [void](New-Item -ItemType Directory -Path (Split-Path -Parent $file) -Force)
   $encoded=($rec.Path.Split('/')|ForEach-Object{[uri]::EscapeDataString($_)}) -join '/'
   Fetch "$raw/AEON-$($m.Id)/$encoded" $file ([long]$rec.Bytes)
   Check-File $file $rec
  }
 }
 if((Get-Content -LiteralPath (Join-Path $dest 'Version.txt') -Raw).Trim() -ne $m.Version){throw 'Versao do pacote divergente.'}
 return $dest
}
function Quote([string]$s){return '"'+$s+'"'}
function Install-Modules([string[]]$requested){
 $c=Refresh-Catalog
 if($requested -contains 'Hub' -and $requested.Count -gt 1){throw 'Atualize o Hub separadamente.'}
 if(($requested|Where-Object{$_ -notin @('Tracker','Hub')}) -and !(Get-Installed Tracker)){$requested=@('Tracker')+$requested}
 $requested=@($names.Keys|Where-Object{$requested -contains $_})
 foreach($id in $requested){
  $m=$c.Modules|Where-Object Id -eq $id
  if(!$m){throw "Modulo ausente: $id"}
  $current=Get-Installed $id
  if($current -and [version]$current -gt [version]$m.Version){throw "Versao local de $id e mais nova."}
  $work=Join-Path $hubData ('job-'+[guid]::NewGuid().ToString('N'))
  [void](New-Item -ItemType Directory -Path $work)
  try{
   Write-Host "Baixando $id $($m.Version)"
   $dest=Prepare $c $m $work
   $script=Join-Path $dest 'Atualizar.ps1'
   $args=@('-NoProfile','-ExecutionPolicy','Bypass','-File',(Quote $script))
   if($id -eq 'Hub' -and $WaitPid){$args+=@('-WaitPid',"$WaitPid")}
   $p=Start-Process powershell.exe -ArgumentList $args -Wait -PassThru -WorkingDirectory $dest
   if($p.ExitCode -ne 0 -or (Get-Installed $id) -ne $m.Version){throw "Instalacao de $id falhou. Confira a janela do instalador."}
   Write-Host "OK: $id $($m.Version)"
  }finally{if((Plain $work) -and (Test-Path -LiteralPath $work)){Remove-Item -LiteralPath $work -Recurse -Force}}
 }
}
function Verify-Module($id){
 if(!(Get-Installed $id)){throw 'Modulo nao instalado.'}
 if($id -eq 'Audio'){throw 'Este instalador legado do Audio nao possui inventario de hashes.'}
 $folder=Join-Path $programs $id;$marker=Get-Content -LiteralPath (Join-Path $folder 'aeon-install.json') -Raw|ConvertFrom-Json
 foreach($f in $marker.Files){
  $rel=$f.Path.Replace('\','/')
  if(!(SafeRel $rel)){throw 'Marcador invalido.'}
  $p=Join-Path $folder $rel
  if(!(Plain $p) -or !(Test-Path -LiteralPath $p) -or (Get-FileHash -LiteralPath $p).Hash -ne $f.Sha256){throw "Divergencia: $rel"}
 }
 Write-Host "Integridade OK: $id"
}
function Remove-Module($id){
 if($id -notin @('Launcher','Library','Vault')){throw 'Este modulo tem remocao manual nesta versao.'}
 if(!(Get-Installed $id)){throw 'Modulo nao instalado.'}
 $p=Join-Path (Join-Path $programs $id) 'Atualizar.ps1'
 Verify-Module $id
 $tmp=Join-Path $hubData ('remove-'+[guid]::NewGuid().ToString('N'))
 [void](New-Item -ItemType Directory -Path $tmp -Force)
 try{
  $copy=Join-Path $tmp 'Atualizar.ps1';Copy-Item -LiteralPath $p -Destination $copy
  & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $copy -Remove
  if($LASTEXITCODE -ne 0 -or (Get-Installed $id)){throw 'Remocao nao concluida.'}
 }finally{if(Plain $tmp){Remove-Item -LiteralPath $tmp -Recurse -Force}}
}
if($SelfTest){
 if(!(SafeRel 'src/App.cs') -or (SafeRel '../save.dat') -or (SafeRel '/Windows') -or (SafeRel 'x/CON') -or (SafeRel 'a//b') -or (SafeRel 'x/abc.') -or (SafeRel 'C:/x')){throw 'SafeRel test failed'}
 $fixture=Join-Path (Split-Path -Parent $PSScriptRoot) 'catalog.json'
 if(Test-Path -LiteralPath $fixture){$valid=Validate-Catalog (Get-Content -LiteralPath $fixture -Raw|ConvertFrom-Json);foreach($m in $valid.Modules){foreach($rec in $m.Files){Check-File (Join-Path (Join-Path (Split-Path -Parent $PSScriptRoot) ("AEON-"+$m.Id)) $rec.Path) $rec}};Write-Output 'PASS: catalog and all source file SHA256 hashes'}
 $test=Join-Path ([IO.Path]::GetTempPath()) ('aeon-hub-catalog-'+[guid]::NewGuid().ToString('N'))
 [void](New-Item -ItemType Directory -Path $test)
 try{
  $dest=Join-Path $test 'catalog.json';$tmp=Join-Path $test 'next.tmp'
  [IO.File]::WriteAllText($tmp,'first');Commit-Catalog $tmp $dest
  if([IO.File]::ReadAllText($dest) -ne 'first'){throw 'Initial catalog failed'}
  [IO.File]::WriteAllText($tmp,'second');Commit-Catalog $tmp $dest
  if([IO.File]::ReadAllText($dest) -ne 'second' -or (Test-Path -LiteralPath $tmp) -or @(Get-ChildItem -LiteralPath $test).Count -ne 1){throw 'Catalog replacement failed'}
  Write-Output 'PASS: initial catalog and repeat atomic replacement'
 }finally{Remove-Item -LiteralPath $test -Recurse -Force}
 Write-Output 'PASS: ZIP path validation'
 exit 0
}
if($Mode -ne 'UI'){
 try{
  $selected=@($Ids.Split(',')|Where-Object{$_})
  foreach($id in $selected){if(!$names.Contains($id)){throw 'Modulo invalido.'}}
  switch($Mode){
   Refresh {[void](Refresh-Catalog);Write-Host 'Catalogo atualizado.'}
   Install {Install-Modules $selected}
   Remove {if($selected.Count -ne 1){throw 'Selecione um modulo.'};Remove-Module $selected[0]}
   Verify {if($selected.Count -ne 1){throw 'Selecione um modulo.'};Verify-Module $selected[0]}
  }
  exit 0
 }catch{Write-Output "ERRO: $($_.Exception.Message)";exit 1}
}

Add-Type -AssemblyName System.Windows.Forms,System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
$bg=[Drawing.ColorTranslator]::FromHtml('#101720')
$surface=[Drawing.ColorTranslator]::FromHtml('#1b2734')
$ink=[Drawing.ColorTranslator]::FromHtml('#f3f6f8')
$dim=[Drawing.ColorTranslator]::FromHtml('#a9b8c6')
$mint=[Drawing.ColorTranslator]::FromHtml('#89e7cf')
$font=New-Object Drawing.Font('Segoe UI',10)
$form=New-Object Windows.Forms.Form
$form.Text='AEON Hub';$form.ClientSize=New-Object Drawing.Size(850,530);$form.MinimumSize=New-Object Drawing.Size(760,510);$form.StartPosition='CenterScreen'
$form.BackColor=$bg;$form.ForeColor=$ink;$form.Font=$font
$head=New-Object Windows.Forms.Label;$head.Text='AEON  /  Hub';$head.Font=New-Object Drawing.Font('Segoe UI Semibold',25);$head.ForeColor=$mint;$head.SetBounds(26,16,500,54);$form.Controls.Add($head)
$subtitle=New-Object Windows.Forms.Label;$subtitle.Text='Gerencie seus modulos';$subtitle.ForeColor=$dim;$subtitle.SetBounds(30,67,600,27);$form.Controls.Add($subtitle)
$list=New-Object Windows.Forms.ListView;$list.View='Details';$list.FullRowSelect=$true;$list.MultiSelect=$false;$list.HideSelection=$false;$list.BorderStyle='None';$list.BackColor=$surface;$list.ForeColor=$ink;$list.SetBounds(28,108,794,252);$list.Anchor='Top,Left,Right,Bottom'
[void]$list.Columns.Add('Modulo',114);[void]$list.Columns.Add('Funcao',218);[void]$list.Columns.Add('Instalado',101);[void]$list.Columns.Add('Disponivel',105);[void]$list.Columns.Add('RAM',85);[void]$list.Columns.Add('Estado',160)
$form.Controls.Add($list)
$status=New-Object Windows.Forms.Label;$status.SetBounds(28,473,794,40);$status.ForeColor=$dim;$status.Anchor='Left,Right,Bottom';$status.Text='Pronto';$form.Controls.Add($status)
function Button([string]$label,[int]$x,[int]$y,[int]$width,[bool]$accent=$false){
 $b=New-Object Windows.Forms.Button;$b.Text=$label;$b.SetBounds($x,$y,$width,39);$b.Anchor='Left,Bottom'
 $b.FlatStyle='Flat';$b.FlatAppearance.BorderSize=0;$b.BackColor=$surface;$b.ForeColor=$ink
 if($accent){$b.BackColor=$mint;$b.ForeColor=$bg};$form.Controls.Add($b);return $b
}
$install=Button 'Instalar / atualizar' 28 376 170 $true
$all=Button 'Atualizar tudo' 206 376 145 $false
$refresh=Button 'Buscar atualizacoes' 359 376 170 $false
$open=Button 'Abrir' 537 376 100 $false
$verify=Button 'Verificar arquivos' 28 424 154 $false
$remove=Button 'Remover' 190 424 110 $false
$startup=New-Object Windows.Forms.CheckBox;$startup.Text='Tracker com Windows';$startup.ForeColor=$dim;$startup.SetBounds(321,429,225,27);$startup.Anchor='Left,Bottom';$form.Controls.Add($startup)
$script:catalog=$null;$script:job=$null;$script:jobLog=$null;$script:jobErr=$null;$script:loading=$false;$script:selfUpdating=$false
function Selected{if($list.SelectedItems.Count -eq 1){return [string]$list.SelectedItems[0].Tag};return $null}
function Set-Buttons{
 $id=Selected;$busy=$null -ne $script:job;$installed=if($id){Get-Installed $id}
 $install.Enabled=(!$busy -and $id -and $script:catalog -and ($script:catalog.Modules|Where-Object Id -eq $id))
 $all.Enabled=(!$busy -and $null -ne $script:catalog)
 $refresh.Enabled=!$busy;$open.Enabled=(!$busy -and $installed -and $id -ne 'Hub')
 $verify.Enabled=(!$busy -and $installed -and $id -ne 'Audio')
 $remove.Enabled=(!$busy -and $installed -and $id -in @('Launcher','Library','Vault'))
 $startup.Enabled=(!$busy -and [bool](Get-Installed Tracker))
}
function Render{
 $selected=Selected;$list.BeginUpdate();try{$list.Items.Clear()
  foreach($id in $names.Keys){
   $v=Get-Installed $id;$m=if($script:catalog){$script:catalog.Modules|Where-Object Id -eq $id}
   $remote=if($m){$m.Version}else{'--'};$state=if(!$v){'Nao instalado'}elseif($m -and [version]$m.Version -gt [version]$v){'Atualizacao'}else{'Instalado'}
   $memory='--'
   if($v -and $exeNames.ContainsKey($id)){
    $proc=@(Get-Process -Name $exeNames[$id] -ErrorAction SilentlyContinue|Where-Object{try{$_.Path -eq (Join-Path (Join-Path $programs $id) ($exeNames[$id]+'.exe'))}catch{$false}})
    if($proc.Count){$memory='{0:N1} MB' -f (($proc|Measure-Object WorkingSet64 -Sum).Sum/1MB);if($state -eq 'Instalado'){$state='Em execucao'}}
   }
   if($id -eq 'Hub'){$memory='{0:N1} MB' -f ((Get-Process -Id $PID).WorkingSet64/1MB)}
   $item=New-Object Windows.Forms.ListViewItem($id);$item.Tag=$id
   foreach($value in @($names[$id],$(if($v){$v}else{'--'}),$remote,$memory,$state)){[void]$item.SubItems.Add([string]$value)}
   if($state -eq 'Atualizacao'){$item.ForeColor=$mint}
   [void]$list.Items.Add($item);if($id -eq $selected){$item.Selected=$true}
  }
  if(!$list.SelectedItems.Count -and $list.Items.Count){$list.Items[0].Selected=$true}
 }finally{$list.EndUpdate()}
 $script:loading=$true
 try{$startup.Checked=[bool](Get-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name AEONTracker -ErrorAction SilentlyContinue)}finally{$script:loading=$false}
 Set-Buttons
}
function Begin-Job([string]$action,[string[]]$ids){
 if($script:job){return}
 try{
  if(!(Plain $hubData)){throw 'Pasta Hub invalida.'}
  [void](New-Item -ItemType Directory -Path $hubData -Force)
  $key=[guid]::NewGuid().ToString('N');$script:jobLog=Join-Path $hubData "$key.log";$script:jobErr=Join-Path $hubData "$key.err"
  $args=@('-NoProfile','-ExecutionPolicy','Bypass','-File',(Quote $script:hubScript),'-Mode',$action)
  if($ids){$args+=@('-Ids',(Quote ($ids -join ',')))}
  $self=($action -eq 'Install' -and $ids -contains 'Hub')
  if($self){$args+=@('-WaitPid',"$PID");$script:selfUpdating=$true}
  $script:job=Start-Process powershell.exe -ArgumentList $args -WorkingDirectory $hubData -WindowStyle Hidden -RedirectStandardOutput $script:jobLog -RedirectStandardError $script:jobErr -PassThru
  $status.Text='Trabalhando...  '+($ids -join ', ');Set-Buttons
  if($self){$form.Close()}
 }catch{$status.Text=$_.Exception.Message}
}
$clock=New-Object Windows.Forms.Timer;$clock.Interval=500
$clock.Add_Tick({
 if($script:job -and $script:job.HasExited){
  $result=$script:job.ExitCode;$msg=(Get-Content -LiteralPath $script:jobLog -Encoding UTF8 -ErrorAction SilentlyContinue|Select-Object -Last 1)
  if(!$msg){$msg='Operacao encerrada.'}
  if($result -ne 0){$status.ForeColor=[Drawing.Color]::Salmon}else{$status.ForeColor=$mint}
  $status.Text=$msg;$script:job.Dispose();$script:job=$null
  try{$script:catalog=Read-Catalog}catch{$status.Text=$_.Exception.Message}
  Render
 }
})
$list.Add_SelectedIndexChanged({Set-Buttons})
$refresh.Add_Click({Begin-Job Refresh @()})
$install.Add_Click({$id=Selected;if($id){if($id -eq 'Hub' -and [Windows.Forms.MessageBox]::Show('O Hub sera fechado para atualizar. Continuar?','AEON','YesNo','Question') -ne 'Yes'){return};Begin-Job Install @($id)}})
$all.Add_Click({
 $ids=@(foreach($m in $script:catalog.Modules){$v=Get-Installed $m.Id;if($m.Id -ne 'Hub' -and $v -and [version]$v -lt [version]$m.Version){$m.Id}})
 if($ids.Count){Begin-Job Install $ids}else{$status.Text='Modulos instalados estao atualizados. O Hub e atualizado individualmente.'}
})
$verify.Add_Click({$id=Selected;if($id){Begin-Job Verify @($id)}})
$remove.Add_Click({$id=Selected;if($id -and [Windows.Forms.MessageBox]::Show("Remover $id? Seus dados serao preservados.",'AEON','YesNo','Question') -eq 'Yes'){Begin-Job Remove @($id)}})
$open.Add_Click({
 $id=Selected;$dir=Join-Path $programs $id
 try{
  switch($id){
   Tracker {Start-Process (Join-Path $dir 'AEONTracker.exe') -ArgumentList '--quiet';Start-Process (Join-Path $dir 'AEONMonitor.exe')}
   Launcher {Start-Process (Join-Path (Join-Path $programs 'Tracker') 'AEONTracker.exe') -ArgumentList '--launcher'}
   Audio {Start-Process explorer.exe -ArgumentList (Quote (Join-Path $dir 'extension'));$status.Text='Audio: carregue a extensao no Opera uma unica vez.'}
   default {Start-Process (Join-Path $dir ($exeNames[$id]+'.exe')) -WorkingDirectory $dir}
  }
 }catch{$status.Text=$_.Exception.Message}
})
$startup.Add_CheckedChanged({
 if($script:loading -or !(Get-Installed Tracker)){return}
 try{
  $k='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
  if($startup.Checked){[void](New-Item $k -Force);Set-ItemProperty -LiteralPath $k -Name AEONTracker -Value ((Quote (Join-Path (Join-Path $programs 'Tracker') 'AEONTracker.exe'))+' --quiet')}
  else{Remove-ItemProperty -LiteralPath $k -Name AEONTracker -ErrorAction SilentlyContinue}
 }catch{$status.Text=$_.Exception.Message}
})
$form.Add_FormClosing({
 if($script:job -and !$script:job.HasExited -and !$script:selfUpdating){
  if([Windows.Forms.MessageBox]::Show('Ha uma operacao em andamento. Fechar o painel? A instalacao continuara.','AEON','YesNo','Question') -ne 'Yes'){$_.Cancel=$true}
 }
})
try{$script:catalog=Read-Catalog}catch{$status.Text=$_.Exception.Message}
Render
$form.Add_Shown({Begin-Job Refresh @()})
$clock.Start()
try{[void]$form.ShowDialog()}finally{$clock.Stop();$clock.Dispose();$form.Dispose()}
