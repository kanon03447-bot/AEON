@echo off
echo Medindo o processo AEONTracker por 15 segundos...
powershell.exe -NoProfile -Command "$p=Get-Process -Name AEONTracker -ErrorAction SilentlyContinue | Select-Object -First 1; if(-not $p){Write-Host 'AEON Tracker nao esta aberto.';exit 1}; $c=$p.CPU; $sw=[Diagnostics.Stopwatch]::StartNew(); Start-Sleep -Seconds 15; $p.Refresh(); if($p.HasExited){Write-Host 'Processo encerrado.';exit 1}; $pct=100*($p.CPU-$c)/$sw.Elapsed.TotalSeconds/[Environment]::ProcessorCount; Write-Host ('CPU media do PC: {0:N3}%%' -f $pct); Write-Host ('RAM working set: {0:N1} MB' -f ($p.WorkingSet64/1MB)); Write-Host ('Memoria privada: {0:N1} MB' -f ($p.PrivateMemorySize64/1MB)); Write-Host 'Nao inclui a carga compartilhada do servico WMI.'"
pause
