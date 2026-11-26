# Temporary hardware test of the paired keypad, with rollback. No key reading.
[CmdletBinding()]param()
$ErrorActionPreference='Stop'
$usb=Join-Path $env:ProgramFiles 'usbipd-win\usbipd.exe';$wsl=Join-Path $env:SystemRoot 'System32\wsl.exe'
if(!(Test-Path -LiteralPath $usb)){throw 'usbipd-win is not installed.'}
$env:PATH=(Split-Path $usb)+';'+$env:PATH
$r=& (Join-Path $PSScriptRoot Inspect-PairedPad.ps1)
if(!$r.ExactBusId -or $r.ExactBusId -notmatch '^\d+-\d+$'){throw 'No unique present bus ID for the paired keyboard.'}
function GetTarget { $rows=(& $usb state | Out-String | ConvertFrom-Json).Devices; if($LASTEXITCODE){throw 'Cannot read usbipd state'}; $rows|Where-Object InstanceId -eq $r.UsbInstance }
$t=GetTarget
if(!$t -or $t.BusId -ne $r.ExactBusId -or $t.PersistedGuid -or $t.ClientIPAddress){throw 'Refusing to change a shared, absent, or ambiguous device.'}
$bus=$t.BusId; $lease=$null
$keeper=Start-Process $wsl -ArgumentList '--system --exec /usr/bin/sleep 120' -WindowStyle Hidden -PassThru
try {
 foreach($module in 'evdev','hid_generic','usbhid'){& $wsl --system -u root --exec /usr/sbin/modprobe $module;if($LASTEXITCODE){throw "Could not load kernel module $module"}}
 $t=GetTarget;if(!$t -or $t.BusId -ne $bus -or $t.PersistedGuid){throw 'Target changed before bind'}
 $b=Start-Process $usb -Verb RunAs -WindowStyle Hidden -ArgumentList @('bind','--busid',$bus) -Wait -PassThru
 if($b.ExitCode){throw "Binding failed: $($b.ExitCode)"}
 $t=GetTarget; if(!$t -or $t.BusId -ne $bus -or !$t.PersistedGuid){throw 'Binding could not be verified; inspect usbipd list.'}; $lease=$t.PersistedGuid
 & $usb attach --wsl --busid $bus; if($LASTEXITCODE){throw 'Could not attach; no forced binding is attempted.'}
 $t=GetTarget;if(!$t.ClientIPAddress -or $t.PersistedGuid -ne $lease){throw 'Attachment was not confirmed'}
 $probe=(Get-Content (Join-Path $PSScriptRoot 'pad-bridge/probe.sh') -Raw -Encoding utf8).Replace("`r",'')
 & $wsl --system -u root --exec /usr/bin/sh -c $probe probe $r.VendorId.ToLowerInvariant() $r.ProductId.ToLowerInvariant()
 if($LASTEXITCODE){throw "Paired Linux event interfaces unavailable: $LASTEXITCODE"}
}finally{
 try{if($lease){$t=GetTarget;if($t -and $t.BusId -eq $bus -and $t.PersistedGuid -eq $lease -and $t.ClientIPAddress){& $usb detach --busid $bus};$u=Start-Process $usb -Verb RunAs -WindowStyle Hidden -ArgumentList @('unbind','--guid',$lease) -Wait -PassThru;if($u.ExitCode){throw 'Restoring original sharing state failed; inspect usbipd list.'};$restored=GetTarget;if(!$restored -or $restored.PersistedGuid -or $restored.ClientIPAddress){throw 'Windows ownership not confirmed'};Write-Host 'Paired pad returned to Windows, not shared.'}}
 finally{if(!$keeper.HasExited){$keeper.Kill()}}
}
