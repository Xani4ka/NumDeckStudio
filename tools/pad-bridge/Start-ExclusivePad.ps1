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
function Exact { @(UsbState |Where-Object InstanceId -eq $device) | Select-Object -First 1 }
function StartReader($exe,$arguments){$info=New-Object Diagnostics.ProcessStartInfo;$info.FileName=$exe;$info.Arguments=$arguments;$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$proc=New-Object Diagnostics.Process;$proc.StartInfo=$info;if(!$proc.Start()){throw 'START_READER'};return $proc}
try {
 if(!(Test-Path $usb)){throw 'NO_USBIPD'};$env:PATH=(Split-Path $usb)+';'+$env:PATH
 $paired=& (Join-Path $PSScriptRoot 'Inspect-PairedPad.ps1'); $bus=$paired.ExactBusId;$device=$paired.UsbInstance
 if(!$bus -or $bus -notmatch '^\d+-\d+$'){throw 'PAD_MISSING'}
 $devices=@(UsbState);$same=@($devices|Where-Object {$_.InstanceId -like ('USB\VID_'+$paired.VendorId+'&PID_'+$paired.ProductId+'\*')});if($same.Count -ne 1){throw 'AMBIGUOUS'}
 $row=Exact;if(!$row -or $row.BusId -ne $bus -or $row.ClientIPAddress){throw 'BUSY'};if(!$row.PersistedGuid -and !$AllowBind){throw 'BIND_REQUIRED'}
 AbortIfStopped
 $vid=$paired.VendorId.ToLowerInvariant();$product=$paired.ProductId.ToLowerInvariant()
 $binary=Join-Path $PSScriptRoot 'reader-linux-amd64';if(!(Test-Path -LiteralPath $binary)){throw 'NO_READER'}
 if($binary -notmatch '^([a-zA-Z]):\\(.+)$'){throw 'LOCAL_PATH_REQUIRED'};$linux='/mnt/'+$Matches[1].ToLowerInvariant()+'/'+$Matches[2].Replace('\','/')
 $keeper=Start-Process $wsl -ArgumentList '--system --exec /usr/bin/sleep infinity' -WindowStyle Hidden -PassThru
 foreach($module in 'evdev','hid_generic','usbhid'){& $wsl --system -u root --exec /usr/sbin/modprobe $module;if($LASTEXITCODE){throw 'NO_WSL_MODULE'}}
 & $wsl --system --exec $linux --absent $vid $product;if($LASTEXITCODE){throw 'WSL_PREFLIGHT'}
 AbortIfStopped;$row=Exact;if(!$row -or $row.BusId -ne $bus -or $row.ClientIPAddress){throw 'IDENTITY_CHANGED'}
 if(!$row.PersistedGuid){if(!$AllowBind){throw 'BIND_REQUIRED'};$bind=Start-Process $usb -Verb RunAs -ArgumentList @('bind','--busid',$bus) -WindowStyle Hidden -PassThru -Wait;if($bind.ExitCode){throw 'BIND_FAILED'}}
 $row=Exact;if(!$row -or $row.BusId -ne $bus -or !$row.PersistedGuid -or $row.ClientIPAddress){throw 'IDENTITY_CHANGED'};$lease=$row.PersistedGuid
 AbortIfStopped;& $usb attach --wsl --busid $bus 1>$null;if($LASTEXITCODE){throw 'ATTACH_FAILED'}
 $row=Exact;if(!$row -or $row.PersistedGuid -ne $lease -or $row.BusId -ne $bus -or !$row.ClientIPAddress){throw 'ATTACH_FAILED'};$ownClient=[string]$row.ClientIPAddress
 AbortIfStopped;$reader=StartReader $wsl ('--system -u root --exec "'+$linux+'" --read '+$vid+' '+$product)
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
