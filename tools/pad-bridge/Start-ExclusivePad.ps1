# Controller is NOT elevated. Only a separate user-initiated usbipd bind may show UAC.
# No stdin/network command channel. Releases go only to the launching editor's stdout.
[CmdletBinding()]param([Parameter(Mandatory)][int]$EditorPid,[Parameter(Mandatory)][Guid]$Session,[switch]$AllowBind)
$ErrorActionPreference='Stop'
$usb=Join-Path $env:ProgramFiles 'usbipd-win\usbipd.exe'; $wsl=Join-Path $env:SystemRoot 'System32\wsl.exe'
$stop=[Threading.EventWaitHandle]::OpenExisting(('Local\NumDeckUsbStop-'+$Session.ToString('N')))
$owner=Get-Process -Id $EditorPid; $reader=$null;$keeper=$null;$ownClient=$null;$lease=$null;$bus=$null;$device=$null
function EndRequested { $owner.HasExited -or $stop.WaitOne(0) }
function AbortIfStopped {if(EndRequested){throw 'CANCELLED'}}
function UsbState { $v=& $usb state;if($LASTEXITCODE){throw 'USB_STATE'};($v -join "`n" |ConvertFrom-Json).Devices }
function Exact {
 $matchesById=@(UsbState | Where-Object InstanceId -eq $device)
 if($matchesById.Count -eq 1){return $matchesById[0]}
}
# Remembered but unplugged devices of the same model have no bus and cannot be confused with this one.
function Select-PadRow($devices,$model,$device,$bus){
 $same=@($devices | Where-Object {$_.BusId -and $_.InstanceId -like ($model+'\*')})
 $atBus=@($devices | Where-Object BusId -eq $bus)
 if($same.Count -ne 1 -or $atBus.Count -ne 1){throw 'AMBIGUOUS'}
 if($atBus[0].InstanceId -ne $device){throw 'IDENTITY_CHANGED'}
 if($atBus[0].ClientIPAddress){throw 'BUSY'}
 return $atBus[0]
}
function Confirm-PadTarget {
 $current=& (Join-Path $PSScriptRoot 'Inspect-PairedPad.ps1') -PadPath $targetPath
 if($current.KeyboardInstance -ne $paired.KeyboardInstance -or $current.UsbInstance -ne $device -or $current.ExactBusId -ne $bus){throw 'IDENTITY_CHANGED'}
 return Select-PadRow @(UsbState) ('USB\VID_'+$paired.VendorId+'&PID_'+$paired.ProductId) $device $bus
}
# Container tools terminate their own distributions on start/stop, which would kill the reader.
# Prefer the user's default distribution, then any other WSL 2 one; empty means the WSL default.
function Select-BridgeDistro($defaultId,$items){
 $usable=@($items | Where-Object {$_.Version -eq 2 -and $_.State -eq 1 -and $_.Name -match '^[A-Za-z0-9._-]+$' -and $_.Name -notmatch '^(docker-desktop|rancher-desktop|podman-)'})
 $pick=@($usable | Where-Object Id -eq $defaultId)+@($usable | Sort-Object Name) | Select-Object -First 1
 if($pick){return $pick.Name}
 return ''
}
function Get-BridgeDistro {
 $root='HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss'
 try{
  $items=@(Get-ChildItem -LiteralPath $root | ForEach-Object {$p=Get-ItemProperty -LiteralPath $_.PSPath;if($p.DistributionName){[pscustomobject]@{Id=$_.PSChildName;Name=$p.DistributionName;Version=$p.Version;State=$p.State}}})
  return Select-BridgeDistro (Get-ItemProperty -LiteralPath $root).DefaultDistribution $items
 }catch{return ''}
}
function StartReader($exe,$arguments){$info=New-Object Diagnostics.ProcessStartInfo;$info.FileName=$exe;$info.Arguments=$arguments;$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$proc=New-Object Diagnostics.Process;$proc.StartInfo=$info;if(!$proc.Start()){throw 'START_READER'};return $proc}
try {
 if(!(Test-Path $usb)){throw 'NO_USBIPD'};$env:PATH=(Split-Path $usb)+';'+$env:PATH
 $targetPath=$env:NUMDECK_PAIRED_PATH;$env:NUMDECK_PAIRED_PATH=$null
 if(!$targetPath){throw 'IDENTITY_CHANGED'}
 $paired=& (Join-Path $PSScriptRoot 'Inspect-PairedPad.ps1') -PadPath $targetPath; $bus=$paired.ExactBusId;$device=$paired.UsbInstance
 if(!$bus -or $bus -notmatch '^\d+-\d+$'){throw 'PAD_MISSING'}
 $row=Confirm-PadTarget;if(!$row.PersistedGuid -and !$AllowBind){throw 'BIND_REQUIRED'}
 AbortIfStopped
 $vid=$paired.VendorId.ToLowerInvariant();$product=$paired.ProductId.ToLowerInvariant()
 $binary=Join-Path $PSScriptRoot 'reader-linux-amd64';if(!(Test-Path -LiteralPath $binary)){throw 'NO_READER'}
 if($binary -notmatch '^([a-zA-Z]):\\(.+)$'){throw 'LOCAL_PATH_REQUIRED'};$linux='/mnt/'+$Matches[1].ToLowerInvariant()+'/'+$Matches[2].Replace('\','/')
 $distro=Get-BridgeDistro;$select=@();$prefix='';$attachTo=@('--wsl')
 if($distro){$select=@('-d',$distro);$prefix='-d '+$distro+' ';$attachTo+=$distro}
 $keeper=Start-Process $wsl -ArgumentList ($prefix+'--system --exec /usr/bin/sleep infinity') -WindowStyle Hidden -PassThru
 & $wsl @select --system -u root --exec /usr/sbin/modprobe -a evdev hid_generic usbhid;if($LASTEXITCODE){throw 'NO_WSL_MODULE'}
 & $wsl @select --system --exec $linux --absent $vid $product;if($LASTEXITCODE){throw 'WSL_PREFLIGHT'}
 AbortIfStopped;$row=Confirm-PadTarget;AbortIfStopped
 if(!$row.PersistedGuid){if(!$AllowBind){throw 'BIND_REQUIRED'};$bind=Start-Process $usb -Verb RunAs -ArgumentList @('bind','--busid',$bus) -WindowStyle Hidden -PassThru -Wait;if($bind.ExitCode){throw 'BIND_FAILED'}}
 $row=Confirm-PadTarget;if(!$row.PersistedGuid){throw 'IDENTITY_CHANGED'};$lease=$row.PersistedGuid
 AbortIfStopped;& $usb attach @attachTo --busid $bus 1>$null;if($LASTEXITCODE){throw 'ATTACH_FAILED'}
 $row=Exact;if(!$row -or $row.PersistedGuid -ne $lease -or $row.BusId -ne $bus -or !$row.ClientIPAddress){throw 'ATTACH_FAILED'};$ownClient=[string]$row.ClientIPAddress
 AbortIfStopped;$reader=StartReader $wsl ($prefix+'--system -u root --exec "'+$linux+'" --read '+$vid+' '+$product)
 $line=$reader.StandardOutput.ReadLineAsync();$ready=$false;$watch=[Diagnostics.Stopwatch]::StartNew()
 while(!(EndRequested)){
  if(!$line.Wait(100)){if(!$ready -and $watch.Elapsed.TotalSeconds -gt 20){throw 'READER_TIMEOUT'};continue}
  $s=$line.Result;if($null -eq $s){throw 'READER_DISCONNECTED'}
  if(!$ready -and $s -ceq 'READY 1'){$ready=$true}elseif(!$ready -or $s -cnotmatch '^RELEASE S[0-9A-F]{2}:[02] [0-9]{1,5}$'){throw 'BAD_FRAME'}
  [Console]::Out.WriteLine($s);[Console]::Out.Flush();$line=$reader.StandardOutput.ReadLineAsync()
 }
}catch{if(!(EndRequested)){ $reason=$_.Exception.Message;if($reason -cnotmatch '^[A-Z_]{2,30}$'){$reason='USB_SETUP_FAILED'};[Console]::Out.WriteLine('ERROR '+$reason) }}
finally{
 try{if($ownClient -and $lease){$row=Exact;if($row -and $row.BusId -eq $bus -and $row.PersistedGuid -eq $lease -and [string]$row.ClientIPAddress -eq $ownClient){& $usb detach --busid $bus 1>$null;if($LASTEXITCODE){[Console]::Out.WriteLine('ERROR DETACH_FAILED')}}}}
 finally{if($reader){if(!$reader.HasExited -and !$reader.WaitForExit(1500)){$reader.Kill()};$reader.Dispose()};if($keeper){if(!$keeper.HasExited){$keeper.Kill()};$keeper.Dispose()};$stop.Dispose();$owner.Dispose()}
}
